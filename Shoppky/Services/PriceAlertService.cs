using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Shoppky.Data;
using Shoppky.Models;

namespace Shoppky.Services
{
    /// <summary>Bound from the "PriceAlerts" configuration section.</summary>
    public class PriceAlertOptions
    {
        public const string Section = "PriceAlerts";

        /// <summary>How often the background check compares prices with alert targets.</summary>
        public int CheckIntervalMinutes { get; set; } = 15;

        /// <summary>New alerts one email address may request per 24 hours (limits use of the form to spam someone).</summary>
        public int MaxNewPerEmailPerDay { get; set; } = 10;

        /// <summary>Unconfirmed alerts can't be confirmed after this many days.</summary>
        public int ConfirmWithinDays { get; set; } = 7;
    }

    public enum AlertRequestResult { EmailSent, SendFailed }
    public enum AlertTokenResult { Done, AlreadyDone, NotFound, Expired, Ended }

    /// <summary>
    /// Price-drop alerts: a visitor asks to be told when a gadget's best in-stock price falls to their
    /// target. They confirm by email first, so nobody can sign up someone else's address. Each alert
    /// sends one email, then ends.
    /// </summary>
    public class PriceAlertService
    {
        private readonly ShoppkyDbContext _db;
        private readonly IEmailSender _email;
        private readonly PriceFormatter _prices;
        private readonly SiteOptions _site;
        private readonly PriceAlertOptions _options;
        private readonly IHostEnvironment _env;
        private readonly ILogger<PriceAlertService> _logger;

        public PriceAlertService(
            ShoppkyDbContext db,
            IEmailSender email,
            PriceFormatter prices,
            IOptions<SiteOptions> site,
            IOptions<PriceAlertOptions> options,
            IHostEnvironment env,
            ILogger<PriceAlertService> logger)
        {
            _db = db;
            _email = email;
            _prices = prices;
            _site = site.Value;
            _options = options.Value;
            _env = env;
            _logger = logger;
        }

        /// <summary>
        /// Alerts need a public base URL for the links in emails (the request's Host header can't be
        /// trusted for that), and a real mail server outside Development.
        /// </summary>
        public bool Enabled => !string.IsNullOrWhiteSpace(_site.BaseUrl) && (_email.DeliversMail || _env.IsDevelopment());

        private string BaseUrl => _site.BaseUrl!.TrimEnd('/');

        public async Task<AlertRequestResult> RequestAsync(Product product, decimal? currentBest, string email, decimal target, CancellationToken ct)
        {
            email = email.Trim().ToLowerInvariant();
            var now = DateTime.UtcNow;

            // Over the daily limit: answer as if it worked, so the form can't be used to probe or spam.
            var recent = await _db.PriceAlerts.CountAsync(a => a.Email == email && a.CreatedAt > now.AddDays(-1), ct);
            if (recent >= _options.MaxNewPerEmailPerDay)
            {
                _logger.LogWarning("Price alert request for product {ProductId} ignored: daily limit reached for one address", product.Id);
                return AlertRequestResult.EmailSent;
            }

            // A new alert for the same gadget replaces the old one.
            var existing = await _db.PriceAlerts
                .Where(a => a.Email == email && a.ProductId == product.Id && a.NotifiedAt == null && a.CancelledAt == null)
                .ToListAsync(ct);
            foreach (var old in existing)
                old.CancelledAt = now;

            var alert = new PriceAlert
            {
                ProductId = product.Id,
                Email = email,
                TargetPrice = target,
                Token = NewToken(),
                CreatedAt = now,
            };
            _db.PriceAlerts.Add(alert);
            await _db.SaveChangesAsync(ct);

            var body =
                $"Hi,\n\n" +
                $"You asked to be emailed when {product.Name} drops to {_prices.Format(target)} or less" +
                (currentBest.HasValue ? $" (the best price right now is {_prices.Format(currentBest.Value)}).\n\n" : ".\n\n") +
                $"Confirm the alert here:\n{BaseUrl}/alerts/{alert.Token}/confirm\n\n" +
                $"To cancel it later:\n{BaseUrl}/alerts/{alert.Token}/cancel\n\n" +
                $"If you didn't ask for this, ignore this email. No alert is set up until you confirm.\n\n" +
                $"{_site.Name}";

            try
            {
                await _email.SendAsync(email, $"Confirm your price alert for {product.Name}", body, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Could not send price alert confirmation {AlertId}", alert.Id);
                alert.CancelledAt = DateTime.UtcNow;
                await _db.SaveChangesAsync(CancellationToken.None);
                return AlertRequestResult.SendFailed;
            }

            _logger.LogInformation("Price alert {AlertId} requested for product {ProductId}", alert.Id, product.Id);
            return AlertRequestResult.EmailSent;
        }

        public async Task<PriceAlert?> FindAsync(string token, CancellationToken ct) =>
            IsWellFormed(token)
                ? await _db.PriceAlerts.Include(a => a.Product).FirstOrDefaultAsync(a => a.Token == token, ct)
                : null;

        public async Task<AlertTokenResult> ConfirmAsync(string token, CancellationToken ct)
        {
            var alert = await FindAsync(token, ct);
            if (alert == null)
                return AlertTokenResult.NotFound;
            if (alert.CancelledAt != null || alert.NotifiedAt != null)
                return AlertTokenResult.Ended;
            if (alert.ConfirmedAt != null)
                return AlertTokenResult.AlreadyDone;
            if (alert.CreatedAt < DateTime.UtcNow.AddDays(-_options.ConfirmWithinDays))
                return AlertTokenResult.Expired;

            alert.ConfirmedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            return AlertTokenResult.Done;
        }

        public async Task<AlertTokenResult> CancelAsync(string token, CancellationToken ct)
        {
            var alert = await FindAsync(token, ct);
            if (alert == null)
                return AlertTokenResult.NotFound;
            if (alert.CancelledAt != null || alert.NotifiedAt != null)
                return AlertTokenResult.AlreadyDone;

            alert.CancelledAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            return AlertTokenResult.Done;
        }

        /// <summary>Emails every confirmed alert whose target has been reached. Returns how many were sent.</summary>
        public async Task<int> NotifyReachedTargetsAsync(CancellationToken ct)
        {
            if (!Enabled)
                return 0;

            const int batchSize = 100;
            var sent = 0;
            while (true)
            {
                var due = await _db.PriceAlerts
                    .Where(a => a.ConfirmedAt != null && a.NotifiedAt == null && a.CancelledAt == null && a.Product!.IsPublished
                        && a.Product.Offers.Any(o => o.InStock && o.Store!.IsActive && o.Price <= a.TargetPrice))
                    .OrderBy(a => a.Id)
                    .Take(batchSize)
                    .Select(a => new
                    {
                        Alert = a,
                        a.Product!.Name,
                        BestPrice = a.Product.Offers.Where(o => o.InStock && o.Store!.IsActive).Min(o => o.Price),
                        BestStore = a.Product.Offers.Where(o => o.InStock && o.Store!.IsActive)
                            .OrderBy(o => o.Price).Select(o => o.Store!.Name).FirstOrDefault(),
                    })
                    .ToListAsync(ct);

                foreach (var item in due)
                {
                    var alert = item.Alert;
                    var body =
                        $"Good news: {item.Name} is now {_prices.Format(item.BestPrice)} at {item.BestStore}, " +
                        $"at or below your target of {_prices.Format(alert.TargetPrice)}.\n\n" +
                        $"Compare prices from every store:\n{BaseUrl}/gadgets/{alert.ProductId}/{Slug.From(item.Name)}\n\n" +
                        $"Prices change often. Check the store's page before you buy.\n" +
                        $"This alert has now ended. To get another, set a new alert on the gadget's page.\n\n" +
                        $"{_site.Name}";

                    try
                    {
                        await _email.SendAsync(alert.Email, $"Price drop: {item.Name} is now {_prices.Format(item.BestPrice)}", body, ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // Left unsent; the next check tries again.
                        _logger.LogError(ex, "Could not send price alert {AlertId}", alert.Id);
                        return sent;
                    }

                    // Saved one at a time, so a crash part-way through never emails anyone twice.
                    alert.NotifiedAt = DateTime.UtcNow;
                    await _db.SaveChangesAsync(ct);
                    sent++;
                }

                if (due.Count < batchSize)
                    return sent;
            }
        }

        private static string NewToken() =>
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

        private static bool IsWellFormed(string? token) =>
            token is { Length: 32 } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    }

    /// <summary>Runs <see cref="PriceAlertService.NotifyReachedTargetsAsync"/> on a timer.</summary>
    public class PriceAlertWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly PriceAlertOptions _options;
        private readonly ILogger<PriceAlertWorker> _logger;

        public PriceAlertWorker(IServiceScopeFactory scopes, IOptions<PriceAlertOptions> options, ILogger<PriceAlertWorker> logger)
        {
            _scopes = scopes;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _options.CheckIntervalMinutes)));
            do
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    var sent = await scope.ServiceProvider.GetRequiredService<PriceAlertService>().NotifyReachedTargetsAsync(stoppingToken);
                    if (sent > 0)
                        _logger.LogInformation("Sent {Count} price alert emails", sent);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Price alert check failed");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}
