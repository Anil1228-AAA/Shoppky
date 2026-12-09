using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Shoppky.Models;
using Shoppky.Services;

namespace Shoppky.Data
{
    public class DatabaseOptions
    {
        public const string Section = "Database";

        /// <summary>Apply pending EF Core migrations at startup. For production you can instead run a migration bundle during deployment.</summary>
        public bool MigrateOnStartup { get; set; }

        /// <summary>Insert sample stores and gadgets when the catalog is empty (for development and demos).</summary>
        public bool SeedSampleData { get; set; }
    }

    public class SeedAdminOptions
    {
        public const string Section = "SeedAdmin";

        public string Username { get; set; } = "admin";
        public string Email { get; set; } = "admin@localhost";

        /// <summary>Supply via environment variable SeedAdmin__Password or user secrets; never commit it.</summary>
        public string? Password { get; set; }
    }

    /// <summary>Runs at startup: migrations, first admin account, optional sample data.</summary>
    public class DbInitializer
    {
        private const string LegacyDefaultPassword = "admin123";

        private readonly ShoppkyDbContext _db;
        private readonly AdminPasswordHasher _hasher;
        private readonly DatabaseOptions _dbOptions;
        private readonly SeedAdminOptions _adminOptions;
        private readonly IHostEnvironment _env;
        private readonly ILogger<DbInitializer> _logger;

        public DbInitializer(
            ShoppkyDbContext db,
            AdminPasswordHasher hasher,
            Microsoft.Extensions.Options.IOptions<DatabaseOptions> dbOptions,
            Microsoft.Extensions.Options.IOptions<SeedAdminOptions> adminOptions,
            IHostEnvironment env,
            ILogger<DbInitializer> logger)
        {
            _db = db;
            _hasher = hasher;
            _dbOptions = dbOptions.Value;
            _adminOptions = adminOptions.Value;
            _env = env;
            _logger = logger;
        }

        public async Task InitializeAsync(CancellationToken ct = default)
        {
            if (!_db.Database.IsRelational())
            {
                // In-memory store: there is nothing to migrate, just build the model.
                _logger.LogInformation("Using the in-memory database. Data is not saved and resets when the app restarts");
                await _db.Database.EnsureCreatedAsync(ct);
            }
            else if (_dbOptions.MigrateOnStartup)
            {
                _logger.LogInformation("Applying database migrations");
                await _db.Database.MigrateAsync(ct);
            }

            await DisableDefaultPasswordAccountsAsync(ct);
            await EnsureAdminAsync(ct);

            if (_dbOptions.SeedSampleData)
                await SampleData.SeedAsync(_db, ct);
        }

        /// <summary>
        /// Earlier versions of the site created admin/admin123. Outside Development, any account
        /// still using that password is deactivated, because the password is public.
        /// </summary>
        private async Task DisableDefaultPasswordAccountsAsync(CancellationToken ct)
        {
            var active = await _db.AdminUsers.Where(u => u.IsActive).ToListAsync(ct);
            foreach (var user in active)
            {
                if (_hasher.Verify(user, LegacyDefaultPassword) == PasswordVerificationResult.Failed)
                    continue;

                if (_env.IsDevelopment())
                {
                    _logger.LogWarning("Admin '{Username}' still uses the default password. Change it before deploying.", user.Username);
                }
                else
                {
                    user.IsActive = false;
                    user.SecurityStamp = Guid.NewGuid().ToString("N");
                    _logger.LogCritical("Deactivated admin '{Username}' because it uses the public default password. Set SeedAdmin__Password to create or reset an admin account.", user.Username);
                }
            }
            await _db.SaveChangesAsync(ct);
        }

        /// <summary>Creates (or re-enables) the seed admin when no active admin exists.</summary>
        private async Task EnsureAdminAsync(CancellationToken ct)
        {
            if (await _db.AdminUsers.AnyAsync(u => u.IsActive, ct))
                return;

            var password = _adminOptions.Password;
            if (string.IsNullOrEmpty(password))
            {
                if (!_env.IsDevelopment())
                {
                    _logger.LogCritical("No active admin account exists. Set the SeedAdmin__Password setting (min {Min} characters) and restart to create one.", AdminPasswordHasher.MinPasswordLength);
                    return;
                }
                password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(12));
                _logger.LogWarning("Created development admin '{Username}' with generated password: {Password}", _adminOptions.Username, password);
            }
            else if (AdminPasswordHasher.Validate(password) is { } error)
            {
                _logger.LogCritical("SeedAdmin password rejected: {Error}", error);
                return;
            }

            var user = await _db.AdminUsers.FirstOrDefaultAsync(u => u.Username == _adminOptions.Username, ct);
            if (user == null)
            {
                user = new AdminUser
                {
                    Username = _adminOptions.Username,
                    Email = _adminOptions.Email,
                    FullName = "Administrator",
                    CreatedAt = DateTime.UtcNow,
                };
                _db.AdminUsers.Add(user);
            }

            user.PasswordHash = _hasher.Hash(user, password);
            user.IsActive = true;
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Seed admin '{Username}' is ready", user.Username);
        }
    }
}
