using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shoppky.Data;
using Shoppky.Infrastructure;
using Shoppky.Services;

var builder = WebApplication.CreateBuilder(args);

// Per-device settings (connection string, admin password) that are never committed.
// Copy appsettings.Local.example.json to appsettings.Local.json on each machine.
// Environment variables and command-line arguments are added again so they still win.
builder.Configuration
    .AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables()
    .AddCommandLine(args);

// ---------- Configuration ----------
builder.Services.Configure<SiteOptions>(builder.Configuration.GetSection(SiteOptions.Section));
builder.Services.Configure<DatabaseOptions>(builder.Configuration.GetSection(DatabaseOptions.Section));
builder.Services.Configure<SeedAdminOptions>(builder.Configuration.GetSection(SeedAdminOptions.Section));
builder.Services.Configure<UploadOptions>(builder.Configuration.GetSection(UploadOptions.Section));
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.Section));
builder.Services.Configure<PriceAlertOptions>(builder.Configuration.GetSection(PriceAlertOptions.Section));
builder.Services.Configure<DataRetentionOptions>(builder.Configuration.GetSection(DataRetentionOptions.Section));

// ---------- Data ----------
// Database:Provider = "SqlServer" (default) or "InMemory". InMemory keeps everything in process
// memory: nothing is created on disk or in any database server, and data resets on restart.
var dbProvider = builder.Configuration.GetValue<string>("Database:Provider") ?? "SqlServer";
if (dbProvider.Equals("InMemory", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddDbContext<ShoppkyDbContext>(options => options.UseInMemoryDatabase("Shoppky"));
}
else
{
    var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    if (string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured. Set ConnectionStrings__DefaultConnection, or set Database__Provider=InMemory.");

    builder.Services.AddDbContext<ShoppkyDbContext>(options =>
        options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));
}

// Keys that encrypt auth and antiforgery cookies live in the database, so sign-ins survive
// restarts and work when the site runs on more than one server.
builder.Services.AddDataProtection()
    .SetApplicationName("Shoppky")
    .PersistKeysToDbContext<ShoppkyDbContext>();

// ---------- App services ----------
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<DbInitializer>();
builder.Services.AddSingleton<AdminPasswordHasher>();
builder.Services.AddSingleton<PriceFormatter>();
builder.Services.AddSingleton<ImageStore>();
builder.Services.AddScoped<OfferCsv>();
builder.Services.AddScoped<PriceAlertService>();
builder.Services.AddHostedService<PriceAlertWorker>();
builder.Services.AddScoped<DataRetentionService>();
builder.Services.AddHostedService<DataRetentionWorker>();

// Email: real SMTP when Email:SmtpHost is set, otherwise messages are only written to the log.
var smtpConfigured = builder.Configuration.GetSection(EmailOptions.Section).Get<EmailOptions>()?.SmtpConfigured == true;
if (smtpConfigured)
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
else
    builder.Services.AddSingleton<IEmailSender, LogEmailSender>();

// ---------- Authentication (admin panel only) ----------
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "shoppky_admin";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.LoginPath = "/admin/login";
        options.LogoutPath = "/admin/logout";
        options.AccessDeniedPath = "/admin/login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events.OnValidatePrincipal = AdminAuth.ValidatePrincipalAsync;
    });
builder.Services.AddAuthorization();

// ---------- MVC ----------
builder.Services.AddControllersWithViews(options =>
{
    // Every unsafe (POST/PUT/DELETE) request must carry an antiforgery token.
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
    options.Cookie.Name = "shoppky_af";
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
});
builder.Services.AddRouting(options => options.LowercaseUrls = true);

// ---------- Rate limiting: slow down password guessing ----------
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AdminAuth.LoginRateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 }));
    // Reviews and price alerts: enough for a person, too few for a spam run.
    options.AddPolicy(PublicForms.RateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 6, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
});

// ---------- Health ----------
builder.Services.AddHealthChecks().AddDbContextCheck<ShoppkyDbContext>("database");

// ---------- Reverse proxy ----------
// When hosted behind nginx, a load balancer or a container ingress, set ReverseProxy__Enabled=true
// so the app sees the real client IP and scheme (needed for HTTPS redirects and rate limiting).
var behindProxy = builder.Configuration.GetValue<bool>("ReverseProxy:Enabled");
if (behindProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

var app = builder.Build();

// ---------- Pipeline ----------
if (behindProxy)
    app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/error/500");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/error/{0}");
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseHttpsRedirection();

var culture = CultureInfo.GetCultureInfo(app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<SiteOptions>>().Value.Culture);
app.UseRequestLocalization(new RequestLocalizationOptions
{
    // One fixed culture: prices and decimal form input always use the site's format.
    DefaultRequestCulture = new RequestCulture(culture),
    SupportedCultures = new[] { culture },
    SupportedUICultures = new[] { culture },
    RequestCultureProviders = new List<IRequestCultureProvider>(),
});

// Product images uploaded in the admin panel. They live outside wwwroot (MapStaticAssets only serves
// files that existed at build time). File names are random and never reused, so they cache forever.
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(app.Services.GetRequiredService<ImageStore>().Folder),
    RequestPath = ImageStore.RequestPath,
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable",
});

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapHealthChecks("/healthz");
app.MapControllers() // every action declares its own route ([HttpGet("...")])
    .WithStaticAssets();

// Say where settings and data come from, so a missing appsettings.Local.json is obvious.
var localSettings = Path.Combine(app.Environment.ContentRootPath, "appsettings.Local.json");
if (File.Exists(localSettings))
    app.Logger.LogInformation("Loaded device settings from {Path}", localSettings);
else
    app.Logger.LogWarning("No device settings file at {Path}. Copy appsettings.Local.example.json there to use SQL Server", localSettings);

if (dbProvider.Equals("InMemory", StringComparison.OrdinalIgnoreCase))
{
    app.Logger.LogWarning("Database provider: InMemory (environment {Environment}). No SQL Server database will be created", app.Environment.EnvironmentName);
}
else
{
    var sql = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(builder.Configuration.GetConnectionString("DefaultConnection"));
    app.Logger.LogInformation("Database provider: SqlServer, server '{Server}', database '{Database}'", sql.DataSource, sql.InitialCatalog);
}

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<DbInitializer>().InitializeAsync();

    if (!scope.ServiceProvider.GetRequiredService<PriceAlertService>().Enabled)
        app.Logger.LogWarning("Price alerts are off: they need Site:BaseUrl and, outside Development, Email:SmtpHost");
    else if (!smtpConfigured)
        app.Logger.LogWarning("No SMTP server configured (Email:SmtpHost): emails are written to this log instead of being sent");
}

app.Run();

/// <summary>Exposed for integration tests (WebApplicationFactory).</summary>
public partial class Program { }
