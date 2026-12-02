using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Shoppky.Models;
using Shoppky.Services;

namespace Shoppky.Controllers
{
    public class HomeController : Controller
    {
        private readonly CatalogService _catalog;
        private readonly ILogger<HomeController> _logger;

        public HomeController(CatalogService catalog, ILogger<HomeController> logger)
        {
            _catalog = catalog;
            _logger = logger;
        }

        [HttpGet("")]
        public async Task<IActionResult> Index(CancellationToken ct)
        {
            var model = await _catalog.GetHomeAsync(CompareList.Read(Request), ct);
            return View(model);
        }

        [HttpGet("privacy")]
        public IActionResult Privacy() => View();

        // ---- Old URLs from the first version of the site, kept so existing links still work ----

        [HttpGet("home/products")]
        public IActionResult LegacyProducts() => RedirectToActionPermanent(nameof(GadgetsController.Index), "Gadgets");

        [HttpGet("home/productdetail/{id:int}")]
        public IActionResult LegacyProductDetail(int id) =>
            RedirectToActionPermanent(nameof(GadgetsController.Detail), "Gadgets", new { id });

        [HttpGet("home/cart")]
        public IActionResult LegacyCart() => RedirectToActionPermanent(nameof(CompareController.Index), "Compare");

        // ---- Errors ----

        /// <summary>
        /// Target of UseExceptionHandler and UseStatusCodePagesWithReExecute. Accepts every HTTP
        /// method because the failed request may have been a POST.
        /// </summary>
        [Route("error/{code:int}")]
        [IgnoreAntiforgeryToken]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error(int code)
        {
            if (code is < 400 or > 599)
                code = 500;

            var exception = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
            if (exception != null)
                _logger.LogError(exception.Error, "Unhandled exception for {Path}", exception.Path);

            Response.StatusCode = code;
            return View(new ErrorViewModel
            {
                StatusCode = code,
                RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
            });
        }
    }
}
