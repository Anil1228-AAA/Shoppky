using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shoppky.Data;
using Shoppky.Models;
using Shoppky.ViewModels;

namespace Shoppky.Controllers.Admin
{
    /// <summary>Moderation queue for visitor reviews. Only approved reviews appear on the site.</summary>
    public class AdminReviewsController : AdminControllerBase
    {
        private const int PageSize = 30;

        private readonly ShoppkyDbContext _db;
        private readonly ILogger<AdminReviewsController> _logger;

        public AdminReviewsController(ShoppkyDbContext db, ILogger<AdminReviewsController> logger)
        {
            _db = db;
            _logger = logger;
        }

        [HttpGet("admin/reviews")]
        public async Task<IActionResult> Index(ReviewStatus status = ReviewStatus.Pending, int page = 1, CancellationToken ct = default)
        {
            var query = _db.Reviews.AsNoTracking().Where(r => r.Status == status);
            var total = await query.CountAsync(ct);
            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            page = Math.Clamp(page, 1, totalPages);

            // Oldest first while waiting, so nothing sits in the queue forever; newest first otherwise.
            query = status == ReviewStatus.Pending
                ? query.OrderBy(r => r.CreatedAt).ThenBy(r => r.Id)
                : query.OrderByDescending(r => r.ModeratedAt).ThenByDescending(r => r.Id);

            var reviews = await query.Include(r => r.Product)
                .Skip((page - 1) * PageSize).Take(PageSize)
                .ToListAsync(ct);

            var counts = await _db.Reviews.GroupBy(r => r.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);

            return View(new AdminReviewsViewModel
            {
                Status = status,
                Reviews = new PagedResult<Review> { Items = reviews, Page = page, PageSize = PageSize, TotalCount = total },
                Counts = counts.ToDictionary(c => c.Key, c => c.Count),
            });
        }

        [HttpPost("admin/reviews/{id:int}/approve")]
        public Task<IActionResult> Approve(int id, ReviewStatus returnStatus, CancellationToken ct) => SetStatusAsync(id, ReviewStatus.Approved, returnStatus, ct);

        [HttpPost("admin/reviews/{id:int}/reject")]
        public Task<IActionResult> Reject(int id, ReviewStatus returnStatus, CancellationToken ct) => SetStatusAsync(id, ReviewStatus.Rejected, returnStatus, ct);

        [HttpPost("admin/reviews/{id:int}/delete")]
        public async Task<IActionResult> Delete(int id, ReviewStatus returnStatus, CancellationToken ct)
        {
            var review = await _db.Reviews.FindAsync(new object[] { id }, ct);
            if (review == null)
                return NotFound();

            _db.Reviews.Remove(review);
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Admin {Actor} deleted review {ReviewId}", User.Identity?.Name, id);
            Success("Review deleted.");
            return RedirectToAction(nameof(Index), new { status = returnStatus });
        }

        private async Task<IActionResult> SetStatusAsync(int id, ReviewStatus status, ReviewStatus returnStatus, CancellationToken ct)
        {
            var review = await _db.Reviews.FindAsync(new object[] { id }, ct);
            if (review == null)
                return NotFound();

            review.Status = status;
            review.ModeratedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            _logger.LogInformation("Admin {Actor} set review {ReviewId} to {Status}", User.Identity?.Name, id, status);
            Success(status == ReviewStatus.Approved ? "Review approved. It's now on the gadget's page." : "Review rejected. It stays hidden.");
            return RedirectToAction(nameof(Index), new { status = returnStatus });
        }
    }
}
