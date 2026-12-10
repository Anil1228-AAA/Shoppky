using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Shoppky.Data;
using Shoppky.Models;

namespace Shoppky.Services
{
    /// <summary>Bound from the "DataRetention" configuration section. The privacy page quotes these values.</summary>
    public class DataRetentionOptions
    {
        public const string Section = "DataRetention";

        /// <summary>Price alerts that were sent or cancelled are deleted this many days after they ended.</summary>
        public int EndedAlertDays { get; set; } = 30;

        /// <summary>Rejected reviews are deleted this many days after they were rejected.</summary>
        public int RejectedReviewDays { get; set; } = 30;

        /// <summary>How often the clean-up runs.</summary>
        public int RunEveryHours { get; set; } = 6;
    }

    /// <summary>
    /// Deletes personal data the site no longer needs: email addresses in price alerts that can no
    /// longer be used, and reviews an admin rejected.
    /// </summary>
    public class DataRetentionService
    {
        private readonly ShoppkyDbContext _db;
        private readonly DataRetentionOptions _options;
        private readonly PriceAlertOptions _alertOptions;
        private readonly ILogger<DataRetentionService> _logger;

        public DataRetentionService(
            ShoppkyDbContext db,
            IOptions<DataRetentionOptions> options,
            IOptions<PriceAlertOptions> alertOptions,
            ILogger<DataRetentionService> logger)
        {
            _db = db;
            _options = options.Value;
            _alertOptions = alertOptions.Value;
            _logger = logger;
        }

        /// <summary>
        /// Days an ended alert is kept. At least 1, because the per-address daily limit on new alerts
        /// counts alerts from the last 24 hours.
        /// </summary>
        public int EndedAlertDays => Math.Max(1, _options.EndedAlertDays);

        public int RejectedReviewDays => Math.Max(0, _options.RejectedReviewDays);

        /// <summary>Unconfirmed alerts are deleted once their confirmation link has expired.</summary>
        public int UnconfirmedAlertDays => Math.Max(1, _alertOptions.ConfirmWithinDays);

        public async Task<(int Alerts, int Reviews)> PurgeAsync(CancellationToken ct)
        {
            var now = DateTime.UtcNow;
            var unconfirmedBefore = now.AddDays(-UnconfirmedAlertDays);
            var endedBefore = now.AddDays(-EndedAlertDays);
            var rejectedBefore = now.AddDays(-RejectedReviewDays);

            var alerts = await DeleteAsync(_db.PriceAlerts.Where(a =>
                // Never confirmed, and the confirmation link has expired.
                (a.ConfirmedAt == null && a.CreatedAt < unconfirmedBefore)
                // Sent or cancelled a while ago.
                || (a.NotifiedAt != null && a.NotifiedAt < endedBefore)
                || (a.CancelledAt != null && a.CancelledAt < endedBefore)), ct);

            var reviews = await DeleteAsync(_db.Reviews.Where(r =>
                r.Status == ReviewStatus.Rejected && (r.ModeratedAt ?? r.CreatedAt) < rejectedBefore), ct);

            if (alerts > 0 || reviews > 0)
                _logger.LogInformation("Data retention: deleted {Alerts} old price alerts and {Reviews} rejected reviews", alerts, reviews);
            return (alerts, reviews);
        }

        private async Task<int> DeleteAsync<T>(IQueryable<T> query, CancellationToken ct) where T : class
        {
            if (_db.Database.IsRelational())
                return await query.ExecuteDeleteAsync(ct);

            // The in-memory provider has no ExecuteDelete.
            var rows = await query.ToListAsync(ct);
            _db.RemoveRange(rows);
            await _db.SaveChangesAsync(ct);
            return rows.Count;
        }
    }

    /// <summary>Runs <see cref="DataRetentionService.PurgeAsync"/> at startup and then on a timer.</summary>
    public class DataRetentionWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly DataRetentionOptions _options;
        private readonly ILogger<DataRetentionWorker> _logger;

        public DataRetentionWorker(IServiceScopeFactory scopes, IOptions<DataRetentionOptions> options, ILogger<DataRetentionWorker> logger)
        {
            _scopes = scopes;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromHours(Math.Max(1, _options.RunEveryHours)));
            do
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<DataRetentionService>().PurgeAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Data retention clean-up failed");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}
