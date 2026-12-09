using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shoppky.Data;
using Shoppky.Services;
using Shoppky.ViewModels;

namespace Shoppky.Controllers
{
    public class GadgetsController : Controller
    {
        private readonly CatalogService _catalog;
        private readonly ShoppkyDbContext _db;
        private readonly ILogger<GadgetsController> _logger;

        public GadgetsController(CatalogService catalog, ShoppkyDbContext db, ILogger<GadgetsController> logger)
        {
            _catalog = catalog;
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
            var model = await _catalog.GetDetailAsync(id, CompareList.Read(Request), includeUnpublished: isAdmin, ct);
            if (model == null)
                return NotFound();

            // One canonical URL per gadget; renamed gadgets redirect from their old slug.
            if (!string.Equals(slug, model.Slug, StringComparison.Ordinal))
                return RedirectToActionPermanent(nameof(Detail), new { id, slug = model.Slug });

            return View(model);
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
