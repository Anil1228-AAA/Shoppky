using Microsoft.AspNetCore.Mvc;
using Shoppky.Services;

namespace Shoppky.Controllers
{
    /// <summary>
    /// Side-by-side comparison of up to <see cref="CompareList.MaxItems"/> gadgets. The selection
    /// lives in a cookie. Add/remove respond with JSON to fetch() calls, and redirect otherwise
    /// so the buttons work without JavaScript.
    /// </summary>
    public class CompareController : Controller
    {
        private readonly CatalogService _catalog;

        public CompareController(CatalogService catalog)
        {
            _catalog = catalog;
        }

        [HttpGet("compare")]
        public async Task<IActionResult> Index(CancellationToken ct)
        {
            var ids = CompareList.Read(Request);
            var model = await _catalog.GetCompareAsync(ids, ct);

            // Drop gadgets that were deleted or unpublished since they were added.
            if (model.Products.Count != ids.Count)
                CompareList.Write(Response, model.Products.Select(p => p.Id).ToList());

            return View(model);
        }

        [HttpPost("compare/add")]
        public async Task<IActionResult> Add(int id, string? returnUrl, CancellationToken ct)
        {
            var ids = await _catalog.FilterExistingAsync(CompareList.Read(Request), ct);
            var exists = (await _catalog.FilterExistingAsync(new[] { id }, ct)).Count == 1;

            string? error = null;
            if (!exists)
                error = "That gadget is no longer available.";
            else if (!ids.Contains(id) && ids.Count >= CompareList.MaxItems)
                error = $"You can compare up to {CompareList.MaxItems} gadgets. Remove one first.";
            else if (!ids.Contains(id))
                ids.Add(id);

            CompareList.Write(Response, ids);
            return Respond(ids, error, error ?? "Added to compare.", returnUrl);
        }

        [HttpPost("compare/remove")]
        public IActionResult Remove(int id, string? returnUrl)
        {
            var ids = CompareList.Read(Request);
            ids.Remove(id);
            CompareList.Write(Response, ids);
            return Respond(ids, null, "Removed from compare.", returnUrl);
        }

        [HttpPost("compare/clear")]
        public IActionResult Clear(string? returnUrl)
        {
            CompareList.Write(Response, Array.Empty<int>());
            return Respond(new List<int>(), null, "Compare list cleared.", returnUrl);
        }

        private IActionResult Respond(List<int> ids, string? error, string message, string? returnUrl)
        {
            if (Request.Headers.XRequestedWith == "XMLHttpRequest")
            {
                return error == null
                    ? Json(new { ok = true, count = ids.Count, ids, message })
                    : StatusCode(StatusCodes.Status409Conflict, new { ok = false, count = ids.Count, ids, message = error });
            }

            TempData[error == null ? "Success" : "Error"] = message;
            // Only redirect within this site.
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(Index));
        }
    }
}
