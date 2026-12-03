# Shoppky

A gadget price-comparison site (ASP.NET Core MVC, .NET 10). Visitors browse gadgets, compare
specs side by side, and click through to stores. Admins manage gadgets, store offers, stores
and admin accounts.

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
- [ ] Sign out; `/admin` then redirects to the login page

## Using SQL Server

Set `Database:Provider` to `SqlServer` (or remove it) and provide
`ConnectionStrings:DefaultConnection`. EF Core migrations are in `Shoppky/Migrations` and are
applied on startup when `Database:MigrateOnStartup` is `true`.

## Front-end libraries

Bootstrap 5.3.3, jQuery 3.7.1 and jQuery Validation are stored in `wwwroot/lib`, listed in
`libman.json`. They must be served locally, because the Content-Security-Policy only allows
scripts and styles from the site itself.
