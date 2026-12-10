# Shoppky

A gadget price-comparison site (ASP.NET Core MVC, .NET 10). Visitors browse gadgets, compare
specs side by side, and click through to stores. Admins manage gadgets, store offers, stores
and admin accounts.

**Setting up on another computer?** Follow [SETUP.md](SETUP.md): prerequisites, LocalDB,
per-device settings, and a checklist for every feature.

## Run it locally (no database needed)

The `Development` environment uses an **in-memory database** with sample data
(`Database:Provider = InMemory` in `appsettings.Development.json`). Nothing is written to disk, and
all data resets when the app restarts.

```powershell
cd Shoppky\Shoppky
dotnet run --launch-profile http      # http://localhost:5274
```

### Admin sign-in

On startup the console prints a generated password:

```
Created development admin 'admin' with generated password: XXXXXXXXXXXX
```

Sign in at <http://localhost:5274/admin/login> with `admin` and that password. To use a fixed
password instead (10 or more characters), set it before running:

```powershell
$env:SeedAdmin__Password = "ChooseAPassword1"
dotnet run --launch-profile http
```

## Basic test checklist

**Public site**
- [ ] Home page (`/`): featured gadgets show with images and best prices
- [ ] All gadgets (`/gadgets`): filter by category, brand and price; sort; paging
- [ ] Search box in the navbar (case-insensitive, e.g. `sony`, `phone`)
- [ ] Gadget detail page: specs, offers per store, "Buy" button goes to the store (`/go/{id}`)
- [ ] "+ Compare" on 2–4 gadgets → navbar badge updates → `/compare` shows a side-by-side table;
      "Show only differences" toggle; remove / clear
- [ ] Privacy page, 404 page (`/nope`), `/robots.txt`, `/sitemap.xml`, `/healthz`
- [ ] Mobile width: navbar collapses into the hamburger menu

**Admin panel** (`/admin`)
- [ ] Wrong password shows an error; correct password opens the dashboard
- [ ] Dashboard counts, "no offers", "stale prices" and "top clicked" lists (click a Buy link on
      the public site first to see clicks)
- [ ] Gadgets: search, create (specs one per line: `Group | Name | Value`), edit, delete
- [ ] Offers on a gadget: add (validation for store, price, MRP ≥ price, URL), update, remove
- [ ] Stores: add, rename, deactivate; deleting a store that still has offers is refused
- [ ] Admins: add a new admin, deactivate / reactivate, change your own password
- [ ] Gadget image: upload a JPEG/PNG/WebP file; a non-image file is refused
- [ ] Bulk prices: download the CSV, edit prices, import; a bad row imports nothing and names the line
- [ ] Reviews: a visitor review stays hidden until approved under **Reviews**

**New features on the public site**
- [ ] Gadget page: price history chart (hover or arrow keys) and "Show price changes as a table"
- [ ] Price-drop alert: in Development the confirmation and alert emails are printed in the console
- [ ] Sign out; `/admin` then redirects to the login page

## Using SQL Server

Each device keeps its own settings in `Shoppky/appsettings.Local.json`, which git ignores, so
passwords and connection strings are never committed:

1. Copy `Shoppky/appsettings.Local.example.json` to `Shoppky/appsettings.Local.json`.
2. Edit the connection string if needed, and set `SeedAdmin:Password` (10+ characters).
3. Run the app. On first start it creates the database and tables (EF Core migrations in
   `Shoppky/Migrations`), adds sample gadgets, and creates the admin account with that password.

The admin password is used only when no active admin exists, which is the case for a new
database. After that, change it in the admin panel (**/admin/account**). Editing the file no
longer changes it.

Settings from environment variables (for example `SeedAdmin__Password`) override the file.

## Personal data

Reviews (name and text) and price alerts (email address) are the only personal data the site keeps.
A background job deletes what is no longer needed (settings in the `DataRetention` section):

- price alerts never confirmed: after `PriceAlerts:ConfirmWithinDays` (7 days);
- price alerts sent or cancelled: after `DataRetention:EndedAlertDays` (30 days);
- rejected reviews: after `DataRetention:RejectedReviewDays` (30 days).

The privacy page (`/privacy`) reads these values, so it stays accurate when you change them. Set
`Site:ContactEmail` to show visitors an address for removal requests.

## Roadmap

Not built yet, roughly in order of value:

- **Automatic price updates** from store APIs or affiliate feeds (today: admin form and CSV import).
- **Affiliate tags** per store, added to outbound `/go/{id}` links.
- **Click analytics** per day, with bot and repeat-click filtering (today: one counter per offer).
- **Tests and CI**: unit tests for CSV import, compare rows, price history and alerts; integration
  tests with `WebApplicationFactory`; a GitHub Actions build.
- **Admin roles, audit log and two-factor sign-in.**
- **Running on more than one server**: shared image storage and a single price-alert worker.
- Category pages in the sitemap; a "my alerts" page; search suggestions.

## Front-end libraries

Bootstrap 5.3.3, jQuery 3.7.1 and jQuery Validation are stored in `wwwroot/lib`, listed in
`libman.json`. They must be served locally, because the Content-Security-Policy only allows
scripts and styles from the site itself.
