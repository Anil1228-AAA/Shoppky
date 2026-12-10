using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Shoppky.Data;
using Shoppky.Infrastructure;
using Shoppky.Models;
using Shoppky.Services;
using Shoppky.ViewModels;

namespace Shoppky.Controllers
{
    public class GadgetsController : Controller
    {
        private readonly CatalogService _catalog;
        private readonly PriceAlertService _alerts;
        private readonly PriceFormatter _prices;
        private readonly ShoppkyDbContext _db;
        private readonly ILogger<GadgetsController> _logger;

        public GadgetsController(CatalogService catalog, PriceAlertService alerts, PriceFormatter prices, ShoppkyDbContext db, ILogger<GadgetsController> logger)
        {
            _catalog = catalog;
            _alerts = alerts;
            _prices = prices;
            _db = db;
            _logger = logger;
        }

        [HttpGet("gadgets")]
        public async Task<IActionResult> Index([FromQuery] CatalogQuery query, CancellationToken ct)
        {
            // Bad numbers in the query string (e.g. minPrice=abc) are ignored rather than failing the page.
            var model = await _catalog.SearchAsync(query, CompareList.Read(Request), ct);
            return View(model);
        }

        [HttpGet("gadgets/{id:int}/{slug?}")]
        public async Task<IActionResult> Detail(int id, string? slug, CancellationToken ct)
        {
            var isAdmin = User.Identity?.IsAuthenticated == true;
            var model = await LoadDetailAsync(id, includeUnpublished: isAdmin, ct);
            if (model == null)
                return NotFound();

            // One canonical URL per gadget; renamed gadgets redirect from their old slug.
            if (!string.Equals(slug, model.Slug, StringComparison.Ordinal))
                return RedirectToActionPermanent(nameof(Detail), new { id, slug = model.Slug });

            return View(model);
        }

        // ============ REVIEWS ============

        [HttpPost("gadgets/{id:int}/reviews")]
        [EnableRateLimiting(PublicForms.RateLimitPolicy)]
        public async Task<IActionResult> AddReview(int id, [Bind(Prefix = "ReviewForm")] ReviewFormModel form, CancellationToken ct)
        {
            var model = await LoadDetailAsync(id, includeUnpublished: false, ct);
            if (model == null)
                return NotFound();

            // Filled-in honeypot: a bot. Answer as if it worked and keep nothing.
            if (!string.IsNullOrEmpty(form.Website))
                return ReviewThanks(id, model.Slug);

            if (!ModelState.IsValid)
            {
                model.ReviewForm = form;
                return View(nameof(Detail), model);
            }

            _db.Reviews.Add(new Review
            {
                ProductId = id,
                AuthorName = form.AuthorName.Trim(),
                Rating = form.Rating,
                Title = string.IsNullOrWhiteSpace(form.Title) ? null : form.Title.Trim(),
                Body = form.Body.Trim(),
                Status = ReviewStatus.Pending,
                CreatedAt = DateTime.UtcNow,
            });
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("New review for product {ProductId} awaiting moderation", id);
            return ReviewThanks(id, model.Slug);
        }

        private IActionResult ReviewThanks(int id, string slug)
        {
            TempData["Success"] = "Thanks for your review! It will appear here once a moderator has approved it.";
            return RedirectToAction(nameof(Detail), null, new { id, slug }, "reviews");
        }

        // ============ PRICE ALERTS ============

        [HttpPost("gadgets/{id:int}/alerts")]
        [EnableRateLimiting(PublicForms.RateLimitPolicy)]
        public async Task<IActionResult> AddAlert(int id, [Bind(Prefix = "AlertForm")] PriceAlertFormModel form, CancellationToken ct)
        {
            if (!_alerts.Enabled)
                return NotFound();

            var model = await LoadDetailAsync(id, includeUnpublished: false, ct);
            if (model == null)
                return NotFound();

            var best = model.BestOffer?.Price;
            if (ModelState.IsValid && best.HasValue && form.TargetPrice >= best)
                ModelState.AddModelError("AlertForm.TargetPrice", $"It's already {_prices.Format(best.Value)} or less. Choose a lower price.");

            if (!ModelState.IsValid)
            {
                model.AlertForm = form;
                return View(nameof(Detail), model);
            }

            var result = await _alerts.RequestAsync(model.Product, best, form.Email, Math.Round(form.TargetPrice, 2), ct);
            if (result == AlertRequestResult.SendFailed)
                TempData["Error"] = "We couldn't send the confirmation email just now. Please try again later.";
            else
                TempData["Success"] = $"Almost done: we've emailed a confirmation link to {form.Email.Trim()}. The alert starts once you click it.";

            return RedirectToAction(nameof(Detail), null, new { id, slug = model.Slug }, "price-alert");
        }

        private async Task<GadgetDetailViewModel?> LoadDetailAsync(int id, bool includeUnpublished, CancellationToken ct)
        {
            var model = await _catalog.GetDetailAsync(id, CompareList.Read(Request), includeUnpublished, ct);
            if (model == null)
                return null;

            model.AlertsEnabled = _alerts.Enabled && model.Product.IsPublished;
            if (model.BestOffer is { } best)
            {
                // Suggest about 5% below today's best price, rounded down to a tidy number.
                var target = best.Price * 0.95m;
                var step = target >= 1000 ? 100m : 1m;
                model.AlertForm.TargetPrice = Math.Max(1, Math.Floor(target / step) * step);
            }
            return model;
        }

        /// <summary>
        /// Outbound "Buy" link. Counts the click, then redirects to the store. Only stored offer
        /// URLs are reachable, so this cannot be used as an open redirect.
        /// </summary>
        [HttpGet("go/{offerId:int}")]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> Go(int offerId, CancellationToken ct)
        {
            var isAdmin = User.Identity?.IsAuthenticated == true;
            var offer = await _db.Offers.AsNoTracking()
                .Where(o => o.Id == offerId && o.Store!.IsActive && (isAdmin || o.Product!.IsPublished))
                .Select(o => new { o.Url })
                .FirstOrDefaultAsync(ct);

            if (offer == null || !HttpUrlAttribute.IsHttpUrl(offer.Url))
                return NotFound();

            if (!isAdmin)
            {
                try
                {
                    if (_db.Database.IsRelational())
                    {
                        // Atomic increment in SQL, safe under concurrent clicks.
                        await _db.Offers.Where(o => o.Id == offerId)
                            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ClickCount, o => o.ClickCount + 1), ct);
                    }
                    else
                    {
                        // The in-memory provider has no ExecuteUpdate.
                        var tracked = await _db.Offers.FindAsync(new object[] { offerId }, ct);
                        if (tracked != null)
                        {
                            tracked.ClickCount++;
                            await _db.SaveChangesAsync(ct);
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Losing a click count must never stop the visitor from reaching the store.
                    _logger.LogWarning(ex, "Could not record click for offer {OfferId}", offerId);
                }
            }

            Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            return Redirect(offer.Url);
        }
    }
}
