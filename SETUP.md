# Setting up Shoppky on a new device

Step-by-step guide to run Shoppky on another Windows computer, with that computer's own SQL Server
LocalDB. Each device keeps its own database and its own settings file. Nothing in git points at a
particular machine.

---

## 1. Install the prerequisites

| What | Why | How to check |
|---|---|---|
| **.NET SDK 10** (or newer) | builds and runs the app (it targets `net10.0`) | `dotnet --list-sdks` |
| **Git** | gets the code | `git --version` |
| **SQL Server LocalDB** | the database on that device | `sqllocaldb info` should list `MSSQLLocalDB` |

- **.NET SDK:** download from <https://dotnet.microsoft.com/download/dotnet/10.0>. The SDK includes
  the ASP.NET Core runtime.
- **LocalDB:** it is installed with Visual Studio when the **"Data storage and processing"** workload
  (or "ASP.NET and web development") is selected. Without Visual Studio, install
  **SQL Server Express** and choose **LocalDB** in the installer.
- Visual Studio or VS Code is optional; everything below works from a terminal.

## 2. Get the code

```powershell
git clone https://github.com/Anil1228-AAA/Shoppky.git
cd Shoppky
```

If you already cloned it earlier, update instead:

```powershell
git pull
```

## 3. Quick check without any database (optional)

This confirms the code builds and runs before you set up SQL Server. The `Development` environment
uses an **in-memory database** with sample data. Nothing is written to disk, and data resets when
the app stops.

```powershell
cd Shoppky
dotnet run --launch-profile http
```

Open <http://localhost:5274>. Stop it with **Ctrl+C**.

## 4. Use SQL Server LocalDB on this device

### 4.1 Make sure LocalDB is running

```powershell
sqllocaldb info MSSQLLocalDB
sqllocaldb start MSSQLLocalDB
```

If `MSSQLLocalDB` doesn't exist yet, create it with `sqllocaldb create MSSQLLocalDB`.

### 4.2 Create this device's settings file

The app reads per-device settings from `Shoppky/appsettings.Local.json`. Git ignores that file, so you
must create it on every device.

```powershell
cd Shoppky            # the project folder, next to Program.cs
copy appsettings.Local.example.json appsettings.Local.json
```

Open `appsettings.Local.json` and check these values:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=(localdb)\\MSSQLLocalDB;Database=ShoppkyDB;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=true"
  },
  "Database": {
    "Provider": "SqlServer",
    "MigrateOnStartup": true,
    "SeedSampleData": true
  },
  "SeedAdmin": {
    "Username": "admin",
    "Email": "admin@localhost",
    "Password": "ChooseYourOwnPassword1"
  }
}
```

- **`Database:Provider` must be `SqlServer`.** It overrides the `InMemory` setting in
  `appsettings.Development.json`.
- **`SeedAdmin:Password`**: at least 10 characters. It is used only to create the first admin
  account in a new database.
- **`SeedSampleData`**: `true` adds demo gadgets, stores, price history and sample reviews to an
  empty database. Set it to `false` if you want to start empty.
- To use SQL Server Express instead of LocalDB, change the server part to `Server=.\\SQLEXPRESS`.

### 4.3 Run the app

```powershell
dotnet run --launch-profile http
```

On the first start the app:

1. creates the `ShoppkyDB` database and all tables (EF Core migrations in `Shoppky/Migrations`:
   `InitialCreate`, then `CoreFeatures`),
2. creates the admin account from `SeedAdmin`,
3. adds the sample data, if `SeedSampleData` is `true`.

The console should show lines like these:

```
Loaded device settings from ...\Shoppky\appsettings.Local.json
Database provider: SqlServer, server '(localdb)\MSSQLLocalDB', database 'ShoppkyDB'
Applying database migrations
Seed admin 'admin' is ready
Now listening on: http://localhost:5274
```

**Existing database from an older version of Shoppky:** you don't need to do anything. The
`CoreFeatures` migration runs on startup, adds the new tables, and starts the price history of every
existing offer from its current price.

**Applying migrations by hand** (optional, if you set `MigrateOnStartup` to `false`):

```powershell
cd ..                 # repository root, where dotnet-tools.json is
dotnet tool restore
dotnet ef database update --project Shoppky
```

`dotnet ef` reads the same `appsettings.Local.json`, so it updates this device's database.

## 5. Sign in to the admin panel

Open <http://localhost:5274/admin/login> and sign in as `admin` with the `SeedAdmin:Password` you
chose. Then change the password under **your username → Change password**. After that, editing the
file no longer changes the password.

## 6. Settings for the new features

All of these work in Development without extra setup. Set them before putting the site online.

| Feature | Setting | Development default | What to do for a real site |
|---|---|---|---|
| Price-drop alerts (links in emails) | `Site:BaseUrl` | `http://localhost:5274` | Set to the public address, e.g. `https://shoppky.example`. Alerts are turned off without it. |
| Sending email | `Email:SmtpHost`, `SmtpPort`, `SmtpUsername`, `SmtpPassword`, `From` | empty: emails are **printed in the console** instead of sent | Fill in your mail provider's SMTP details in `appsettings.Local.json`. Outside Development, alerts stay off until SMTP is set. |
| Alert check interval | `PriceAlerts:CheckIntervalMinutes` | 1 minute | 15 (the default) is fine. |
| Uploaded product images | `Uploads:Path` | `App_Data/uploads` inside the project folder | Any folder that persists across deployments. Git ignores `App_Data/`. |
| Deleting old personal data | `DataRetention:EndedAlertDays`, `RejectedReviewDays` | 30 days each | Keep or shorten. The privacy page shows whatever you set. |
| Contact address on the privacy page | `Site:ContactEmail` | empty | An address where visitors can ask for their review or alert to be removed. |

If you use the `https` launch profile, change `Site:BaseUrl` to `https://localhost:7272` in
`appsettings.Local.json` so links in emails match.

## 7. Check that the new features work

**Price history**
- [ ] Open a gadget page: a **Price history** chart appears under the price table, with the lowest
      price of the last 90 days.
- [ ] Hover over the chart (or Tab to it and use the arrow keys): a tooltip shows the date and price.
- [ ] "Show price changes as a table" lists the same data.
- [ ] Admin: change an offer's price and save. The chart and table now show today's new price.

**Bulk prices (CSV)**
- [ ] Admin → **Bulk prices** → **Download prices CSV**. Open the file in Excel.
- [ ] Change a few prices, save it as CSV, and import it. The success message shows how many changed.
- [ ] Import a file with a mistake (for example a price of `abc`): nothing changes, and the error
      gives the line number.

**Price-drop alerts**
- [ ] On a gadget page, fill in **Get a price-drop alert** with an email and a target below the best price.
- [ ] Without SMTP, the confirmation email appears in the **console window**. Open the confirm link
      and press **Confirm alert**.
- [ ] Admin: lower an offer's price to the target or below. Within a minute, the console shows the
      "Price drop" email.
- [ ] The cancel link in the confirmation email ends the alert.

**Image uploads**
- [ ] Admin → edit a gadget → choose a JPEG, PNG or WebP file → **Save details**. The image shows
      on the site.
- [ ] Uploading a file that isn't an image (for example a renamed `.txt`) is refused.

**Reviews**
- [ ] On a gadget page, submit a review. It does **not** appear yet.
- [ ] Admin → **Reviews** → **Approve**. The review now appears on the gadget page, and the dashboard
      count of reviews awaiting approval goes down.

## 8. Troubleshooting

| Message or symptom | Fix |
|---|---|
| `Connection string 'DefaultConnection' is not configured` | `appsettings.Local.json` is missing or in the wrong folder. It belongs in `Shoppky/`, next to `Program.cs`. |
| `No device settings file at ...` and data disappears on restart | Same cause: without the file the app uses the in-memory database. |
| `A network-related or instance-specific error ... (localdb)` | LocalDB isn't installed or isn't running: `sqllocaldb start MSSQLLocalDB`. |
| `No active admin account exists` | Set `SeedAdmin:Password` (10+ characters) and restart. |
| `Failed to bind to address ... 5274` | Another program uses that port. Stop it, or run with `dotnet run --urls http://localhost:5300` (and update `Site:BaseUrl` to match). |
| Price alert form doesn't appear on gadget pages | `Site:BaseUrl` is empty, or (outside Development) `Email:SmtpHost` isn't set. The console warns about this at startup. |
| Too many submissions in a row get "429 Too Many Requests" | Rate limiting for reviews and alerts (6 per 10 minutes per visitor). Wait a few minutes. |

## Notes for later

- **More than one server:** uploaded images are stored on the server's disk, so all servers need
  the same shared folder (or move images to blob storage). The price-alert check would also run on
  every server, so the same alert could be emailed twice.
- **Automatic price updates from stores** are not built yet. Each store needs its own API or
  affiliate feed and credentials. Until then, use the CSV bulk update.
