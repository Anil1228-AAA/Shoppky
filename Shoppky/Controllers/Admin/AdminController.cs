using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Shoppky.Data;
using Shoppky.Infrastructure;
using Shoppky.Models;
using Shoppky.Services;
using Shoppky.ViewModels;

namespace Shoppky.Controllers.Admin
{
    /// <summary>Sign-in, dashboard, admin accounts.</summary>
    public class AdminController : AdminControllerBase
    {
        private const int StaleOfferDays = 14;

        private readonly ShoppkyDbContext _db;
        private readonly AdminPasswordHasher _hasher;
        private readonly ILogger<AdminController> _logger;

        public AdminController(ShoppkyDbContext db, AdminPasswordHasher hasher, ILogger<AdminController> logger)
        {
            _db = db;
            _hasher = hasher;
            _logger = logger;
        }

        // ============ SIGN IN / OUT ============

        [AllowAnonymous]
        [HttpGet("admin/login")]
        public IActionResult Login(string? returnUrl)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction(nameof(Dashboard));
            return View(new LoginViewModel { ReturnUrl = returnUrl });
        }

        [AllowAnonymous]
        [HttpPost("admin/login")]
        [EnableRateLimiting(AdminAuth.LoginRateLimitPolicy)]
        public async Task<IActionResult> Login(LoginViewModel model, CancellationToken ct)
        {
            if (!ModelState.IsValid)
                return View(model);

            var user = await _db.AdminUsers.FirstOrDefaultAsync(u => u.Username == model.Username.Trim(), ct);

            // Verify even for unknown users so response time doesn't reveal which usernames exist.
            var result = _hasher.Verify(user ?? new AdminUser { PasswordHash = DummyHash.Value }, model.Password);

            if (user == null || !user.IsActive || result == PasswordVerificationResult.Failed)
            {
                _logger.LogWarning("Failed admin sign-in for {Username} from {Ip}", model.Username, HttpContext.Connection.RemoteIpAddress);
                ModelState.AddModelError(string.Empty, "Invalid username or password.");
                model.Password = string.Empty;
                return View(model);
            }

            if (result == PasswordVerificationResult.SuccessRehashNeeded)
                user.PasswordHash = _hasher.Hash(user, model.Password); // upgrades legacy SHA-256 hashes

            user.LastLogin = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AdminAuth.CreatePrincipal(user));
            _logger.LogInformation("Admin {Username} signed in", user.Username);

            return Url.IsLocalUrl(model.ReturnUrl) ? LocalRedirect(model.ReturnUrl!) : RedirectToAction(nameof(Dashboard));
        }

        [HttpPost("admin/logout")]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }

        private static readonly Lazy<string> DummyHash = new(() =>
            new PasswordHasher<AdminUser>().HashPassword(new AdminUser(), Guid.NewGuid().ToString()));

        // ============ DASHBOARD ============

        [HttpGet("admin")]
        public async Task<IActionResult> Dashboard(CancellationToken ct)
        {
            var staleBefore = DateTime.UtcNow.AddDays(-StaleOfferDays);

            var model = new DashboardViewModel
            {
                TotalProducts = await _db.Products.CountAsync(ct),
                PublishedProducts = await _db.Products.CountAsync(p => p.IsPublished, ct),
                TotalOffers = await _db.Offers.CountAsync(ct),
                ActiveStores = await _db.Stores.CountAsync(s => s.IsActive, ct),
                TotalClicks = await _db.Offers.SumAsync(o => o.ClickCount, ct),
                PendingReviews = await _db.Reviews.CountAsync(r => r.Status == ReviewStatus.Pending, ct),
                ActiveAlerts = await _db.PriceAlerts.CountAsync(a => a.ConfirmedAt != null && a.NotifiedAt == null && a.CancelledAt == null, ct),
                WithoutOffers = await _db.Products.AsNoTracking()
                    .Where(p => p.IsPublished && !p.Offers.Any(o => o.InStock && o.Store!.IsActive))
                    .OrderBy(p => p.Name).Take(10).ToListAsync(ct),
                StaleOffers = await _db.Offers.AsNoTracking()
                    .Include(o => o.Product).Include(o => o.Store)
                    .Where(o => o.LastCheckedAt < staleBefore)
                    .OrderBy(o => o.LastCheckedAt).Take(10).ToListAsync(ct),
                TopClicked = await _db.Offers.AsNoTracking()
                    .Include(o => o.Product).Include(o => o.Store)
                    .Where(o => o.ClickCount > 0)
                    .OrderByDescending(o => o.ClickCount).Take(10).ToListAsync(ct),
                StaleAfterDays = StaleOfferDays,
            };
            return View(model);
        }

        // ============ ADMIN USERS ============

        [HttpGet("admin/users")]
        public async Task<IActionResult> Users(CancellationToken ct)
        {
            ViewBag.CurrentUserId = CurrentUserId;
            var users = await _db.AdminUsers.AsNoTracking().OrderBy(u => u.Username).ToListAsync(ct);
            return View(users);
        }

        [HttpGet("admin/users/new")]
        public IActionResult AddUser() => View(new AdminUserCreateModel());

        [HttpPost("admin/users/new")]
        public async Task<IActionResult> AddUser(AdminUserCreateModel model, CancellationToken ct)
        {
            model.Username = model.Username?.Trim() ?? string.Empty;
            model.Email = model.Email?.Trim() ?? string.Empty;

            if (!ModelState.IsValid)
                return View(model);

            if (await _db.AdminUsers.AnyAsync(u => u.Username == model.Username || u.Email == model.Email, ct))
            {
                ModelState.AddModelError(string.Empty, "That username or email is already in use.");
                return View(model);
            }

            var user = new AdminUser
            {
                Username = model.Username,
                Email = model.Email,
                FullName = string.IsNullOrWhiteSpace(model.FullName) ? null : model.FullName.Trim(),
                CreatedAt = DateTime.UtcNow,
            };
            user.PasswordHash = _hasher.Hash(user, model.Password);
            _db.AdminUsers.Add(user);

            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogWarning(ex, "Could not create admin {Username}", model.Username);
                ModelState.AddModelError(string.Empty, "That username or email is already in use.");
                return View(model);
            }

            _logger.LogInformation("Admin {Actor} created admin {Username}", User.Identity?.Name, user.Username);
            Success($"Admin '{user.Username}' created.");
            return RedirectToAction(nameof(Users));
        }

        [HttpPost("admin/users/{id:int}/toggle")]
        public async Task<IActionResult> ToggleUser(int id, CancellationToken ct)
        {
            if (id == CurrentUserId)
            {
                Error("You can't deactivate your own account.");
                return RedirectToAction(nameof(Users));
            }

            var user = await _db.AdminUsers.FindAsync(new object[] { id }, ct);
            if (user == null)
                return NotFound();

            user.IsActive = !user.IsActive;
            user.SecurityStamp = Guid.NewGuid().ToString("N"); // signs the user out everywhere
            await _db.SaveChangesAsync(ct);

            _logger.LogInformation("Admin {Actor} set {Username} active={Active}", User.Identity?.Name, user.Username, user.IsActive);
            Success($"'{user.Username}' is now {(user.IsActive ? "active" : "deactivated")}.");
            return RedirectToAction(nameof(Users));
        }

        // ============ OWN ACCOUNT ============

        [HttpGet("admin/account")]
        public IActionResult Account() => View(new ChangePasswordModel());

        [HttpPost("admin/account")]
        public async Task<IActionResult> Account(ChangePasswordModel model, CancellationToken ct)
        {
            if (!ModelState.IsValid)
                return View(model);

            var user = await _db.AdminUsers.FindAsync(new object[] { CurrentUserId }, ct);
            if (user == null)
                return Forbid();

            if (_hasher.Verify(user, model.CurrentPassword) == PasswordVerificationResult.Failed)
            {
                ModelState.AddModelError(nameof(model.CurrentPassword), "Current password is incorrect.");
                return View(new ChangePasswordModel());
            }

            user.PasswordHash = _hasher.Hash(user, model.NewPassword);
            user.SecurityStamp = Guid.NewGuid().ToString("N"); // signs out other sessions
            await _db.SaveChangesAsync(ct);

            // Re-issue this session's cookie with the new stamp.
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AdminAuth.CreatePrincipal(user));
            Success("Password changed. Other sessions have been signed out.");
            return RedirectToAction(nameof(Dashboard));
        }
    }
}
