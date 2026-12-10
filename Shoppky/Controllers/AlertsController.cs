using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Shoppky.Infrastructure;
using Shoppky.Services;
using Shoppky.ViewModels;

namespace Shoppky.Controllers
{
    /// <summary>
    /// Links from price-alert emails. Opening a link only shows a page with a button; the change
    /// happens when the visitor presses it (a POST), because mail scanners open links on their own.
    /// </summary>
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public class AlertsController : Controller
    {
        private readonly PriceAlertService _alerts;

        public AlertsController(PriceAlertService alerts)
        {
            _alerts = alerts;
        }

        [HttpGet("alerts/{token}/confirm")]
        public Task<IActionResult> Confirm(string token, CancellationToken ct) => ShowAsync(token, AlertPageAction.Confirm, null, ct);

        [HttpPost("alerts/{token}/confirm")]
        [EnableRateLimiting(PublicForms.RateLimitPolicy)]
        public async Task<IActionResult> ConfirmPost(string token, CancellationToken ct) =>
            await ShowAsync(token, AlertPageAction.Confirm, await _alerts.ConfirmAsync(token, ct), ct);

        [HttpGet("alerts/{token}/cancel")]
        public Task<IActionResult> Cancel(string token, CancellationToken ct) => ShowAsync(token, AlertPageAction.Cancel, null, ct);

        [HttpPost("alerts/{token}/cancel")]
        [EnableRateLimiting(PublicForms.RateLimitPolicy)]
        public async Task<IActionResult> CancelPost(string token, CancellationToken ct) =>
            await ShowAsync(token, AlertPageAction.Cancel, await _alerts.CancelAsync(token, ct), ct);

        private async Task<IActionResult> ShowAsync(string token, AlertPageAction action, AlertTokenResult? result, CancellationToken ct)
        {
            Response.Headers["X-Robots-Tag"] = "noindex, nofollow";

            // Alerts that ended or expired are deleted after a while (DataRetentionService),
            // so an old link from an email lands here.
            var alert = await _alerts.FindAsync(token, ct);
            if (alert == null)
            {
                Response.StatusCode = StatusCodes.Status404NotFound;
                return View("Gone");
            }

            return View("Manage", new AlertPageViewModel { Alert = alert, Token = token, Action = action, Result = result });
        }
    }
}
