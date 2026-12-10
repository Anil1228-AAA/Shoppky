using Microsoft.AspNetCore.Mvc;
using Shoppky.Services;
using Shoppky.ViewModels;

namespace Shoppky.Controllers.Admin
{
    /// <summary>Bulk price updates: export every offer as CSV, edit it in a spreadsheet, import it back.</summary>
    public class AdminPricesController : AdminControllerBase
    {
        private readonly OfferCsv _csv;
        private readonly ILogger<AdminPricesController> _logger;

        public AdminPricesController(OfferCsv csv, ILogger<AdminPricesController> logger)
        {
            _csv = csv;
            _logger = logger;
        }

        [HttpGet("admin/prices")]
        public IActionResult Index() => View(new PriceImportViewModel());

        [HttpGet("admin/prices/export")]
        public async Task<IActionResult> Export(CancellationToken ct)
        {
            var bytes = await _csv.ExportAsync(ct);
            return File(bytes, "text/csv; charset=utf-8", $"shoppky-prices-{DateTime.UtcNow:yyyy-MM-dd}.csv");
        }

        [HttpPost("admin/prices/import")]
        [RequestSizeLimit(OfferCsv.MaxBytes + 64 * 1024), RequestFormLimits(MultipartBodyLengthLimit = OfferCsv.MaxBytes + 64 * 1024)]
        public async Task<IActionResult> Import(IFormFile? file, CancellationToken ct)
        {
            if (file == null || file.Length == 0)
            {
                Error("Choose a CSV file to import.");
                return RedirectToAction(nameof(Index));
            }
            if (file.Length > OfferCsv.MaxBytes)
            {
                Error($"The file is larger than {OfferCsv.MaxBytes / (1024 * 1024)} MB. Split it into smaller files.");
                return RedirectToAction(nameof(Index));
            }

            await using var stream = file.OpenReadStream();
            var result = await _csv.ImportAsync(stream, ct);

            if (result.Succeeded)
            {
                _logger.LogInformation("Admin {Actor} imported prices: {Added} added, {Updated} updated, {Unchanged} unchanged",
                    User.Identity?.Name, result.Added, result.Updated, result.Unchanged);
            }

            return View(nameof(Index), new PriceImportViewModel { Result = result, FileName = Path.GetFileName(file.FileName) });
        }
    }
}
