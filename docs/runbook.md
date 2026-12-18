# Runbook

> **At a Glance — Local Dev, Credentials & Verification**
>
> | Item | Value |
> | --- | --- |
> | **Local URLs** | `http://localhost:5233` (HTTP) · `https://localhost:7240` (HTTPS) · `http://localhost:5233/health` (Health) |
> | **Database** | `MSSQLLocalDB` (`CCIScoveryDb`) locally; relational SQLite in `Testing` |
> | **Uploads (Local)** | `wwwroot/uploads/posters` & `App_Data/profiles` (auto-used when `Uploads:BlobConnectionString` is empty) |
> | **Test Suite** | **311 NUnit 4 tests** (`62` Unit across 7 files + `249` Integration across 18 files) |
> | **Cloud Hosting** | Azure App Service + Azure SQL + Azure Blob Storage (Free Tier LRS Hot) → [`azure-deployment.md`](azure-deployment.md) |
>
> **Quick-Start Commands (PowerShell from `cciscovery/`):**
> ```powershell
> dotnet tool restore
> sqllocaldb create MSSQLLocalDB; sqllocaldb start MSSQLLocalDB
> dotnet ef database update --project src/CCIScovery.Web
> dotnet run --project src/CCIScovery.Web
> ```
>
> **5 Standing Verification Commands (run in order after every code or doc edit):**
> ```powershell
> dotnet csharpier format .
> dotnet csharpier check .
> dotnet build CCIScovery.sln --configuration Release /warnaserror
> dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
> node scripts/verify-docs.mjs
> ```

---

## Local development demo credentials

Available **only** when `ASPNETCORE_ENVIRONMENT=Development` and `Database:SeedDemoData=true` (`DatabaseInitializer` refuses demo password seeding outside `Development` and `Testing`):

| Role | Email | Password | Default Landing / Key Routes |
| --- | --- | --- | --- |
| **Administrator** | `admin@cciscovery.local` | `Admin@123!` | `/Admin`, `/Admin/Events/Pending`, `/Admin/Events/Approved`, `/Admin/Organizations`, `/Admin/Users` |
| **Organization (AWSCC)** | `org.awscc@cciscovery.local` | `OrgRep@123!` | `/Organizations/Manage`, `/Organizations/Events/Create`, `/Organizations/Profile`, `/Organizations/{id}`, `/Attendance/Scan/{eventId}` |
| **Student** | `student@cciscovery.local` | `Student@123!` | `/`, `/Events`, `/Registrations/Mine`, `/Bookmarks/Mine`, `/Schedule`, `/Profile`, `/Attendance/Ticket/{registrationId}` |

---

## Run locally

> [!NOTE]
> Local `MSSQLLocalDB` is used for daily development and as the offline defense fallback. Leave `Uploads:BlobConnectionString` empty (the default in `appsettings.json`) so runtime image uploads (posters, organization logos, student photos) automatically use local disk (`wwwroot/uploads/posters` and `App_Data/profiles`) with zero cloud dependency. For cloud hosting on **Azure App Service + Azure SQL Database + Azure Blob Storage (Free Tier LRS Hot)**, follow [`azure-deployment.md`](azure-deployment.md).

### Prerequisites

- **.NET 10 SDK** (`10.0.100` or newer `10.0.x`; pinned by `global.json`)
- **Microsoft SQL Server LocalDB** (`MSSQLLocalDB`, installed automatically with Visual Studio ASP.NET / Data workloads) or another SQL Server instance
- **Git** (`2.40+`)
- **Node.js 22+** (only needed to run `node scripts/verify-docs.mjs` locally; not required to run the web app)
- **Visual Studio 2022 / 2026** (optional; full CLI workflow works in PowerShell or VS Code)

### First-time setup (PowerShell from repository root `cciscovery/`)

1. Restore local .NET tools (`dotnet-ef` and `csharpier` from `dotnet-tools.json`):
   ```powershell
   dotnet tool restore
   ```
2. Ensure SQL Server LocalDB is created and running:
   ```powershell
   sqllocaldb create MSSQLLocalDB
   sqllocaldb start MSSQLLocalDB
   ```
3. Apply the EF Core Code-First migrations to create `CCIScoveryDb`:
   ```powershell
   dotnet ef database update --project src/CCIScovery.Web
   ```
4. Launch the application in Development mode (seeds local demo organizations, accounts, and sample events idempotently on first boot):
   ```powershell
   dotnet run --project src/CCIScovery.Web
   ```
5. Open `http://localhost:5233` (or `https://localhost:7240` when using `--launch-profile https`) to browse **CCIScovery Event Discovery**, or check `http://localhost:5233/health` to confirm `"status": "Healthy"`.

### Running from Visual Studio

1. Open `CCIScovery.sln` in Visual Studio.
2. Confirm `CCIScovery.Web` is the Startup Project.
3. Press **F5** (or **Ctrl+F5**). `Database:AutoMigrate` and `Database:SeedDemoData` are enabled in `appsettings.Development.json`, so LocalDB is migrated and seeded automatically on first launch.

---

## Verify

Run all 5 standing quality checks from the repository root (`cciscovery/`):

```powershell
# 1. Auto-format C# files
dotnet csharpier format .

# 2. Verify C# code formatting (zero diffs)
dotnet csharpier check .

# 3. Strict Release build (warnings treated as errors + .NET analyzers)
dotnet build CCIScovery.sln --configuration Release /warnaserror

# 4. Full NUnit 4 suite (62 Unit + 249 Integration = 311 tests; relational SQLite with FK & UNIQUE enforcement)
dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal

# 5. Documentation, link, stub, and CI hygiene check
node scripts/verify-docs.mjs
```

A pass means:
- `csharpier check` exits `0` with zero unformatted `.cs` files.
- `dotnet build` reports `0 Warning(s)` and `0 Error(s)`.
- `dotnet test` passes all **311** tests:
  - **7 Unit suites (62 tests):** `AttendanceWindowTests`, `BlobUploadStoreTests`, `EventCapacityCalculatorTests`, `LiveUpdateTrackerTests`, `ModelAndHelperTests`, `PhilippineTimeTests`, `ScheduleConflictDetectorTests`.
  - **18 Integration suites (249 tests):** `AdminTests`, `DemoSeederTests`, `AttendanceTests`, `AuthAndRbacTests`, `BookmarksTests`, `CloudReadinessTests`, `DatabaseConstraintsTests`, `EventDiscoveryTests`, `EventLifecycleIntegrationTests`, `HealthEndpointTests`, `InfoPagesTests`, `LiveUpdatesTests`, `OrganizationRegistrationAndFeedTests`, `OrganizationsTests`, `PosterUploadTests`, `ProfileTests`, `RegistrationsTests`, `SecurityAndRemediationTests`.
- `verify-docs.mjs` exits `0` with all required files present, zero stub markers, and zero broken relative links.

---

## Release

Before merging to `prod`, deploying to Azure App Service ([`azure-deployment.md`](azure-deployment.md)), or preparing the final COMP 019 presentation build:

1. Run the 5 Verify commands above cleanly on the target branch.
2. Confirm any approved EF Core model changes have a corresponding migration in `src/CCIScovery.Web/Data/Migrations/` and that `dotnet ef database update --project src/CCIScovery.Web` succeeds on a clean database.
3. Confirm `appsettings.json` keeps `Database:AutoMigrate: false`, `Database:SeedDemoData: false`, `Database:SeedOrganizations: false`, and `Database:SeedSampleEvents: false` so production deployments never auto-seed demo credentials.
4. Check GitHub Actions CI (`ci.yml`) is green on the pull request, PR description follows `.github/PULL_REQUEST_TEMPLATE.md`, and Azure App Service environment variables (`ConnectionStrings__DefaultConnection`, `Database__AutoMigrate`, `Database__SeedOrganizations`, `Database__BootstrapAdminEmail`, `Database__BootstrapAdminPassword`, `Logging__DisableFileSink`, `AllowedHosts`, and optional `Uploads__BlobConnectionString` / `Uploads__BlobContainer`) are configured per [`azure-deployment.md`](azure-deployment.md).

---

## Troubleshoot

| Symptom | Likely cause | Fix |
| --- | --- | --- |
| `dotnet ef` or `dotnet csharpier` command not found | Local tool manifest not restored yet | Run `dotnet tool restore` from repository root `cciscovery/`. |
| SQL connection error to `(localdb)\mssqllocaldb` | LocalDB instance not created or stopped | Run `sqllocaldb create MSSQLLocalDB` then `sqllocaldb start MSSQLLocalDB`. |
| `dotnet build` fails on analyzer or formatting warning | Code style or CA analyzer issue under `TreatWarningsAsErrors` | Run `dotnet csharpier format .` and fix the reported CA diagnostic; never weaken `TreatWarningsAsErrors`. |
| `GET /Events/Details/{id}` returns `404` for a newly inserted event | Event `Status` is still `Draft`, `PendingApproval`, or `Rejected` (or org is `Suspended`) | Only `EventStatus.Approved` events from non-suspended organizations are publicly visible; approve the event or inspect `Events.Status` in SQL Server. |
| Logs not appearing in `logs/` | Running under `Testing` (`Logging:DisableFileSink=true`) or Azure App Service (`WEBSITE_INSTANCE_ID` set) | Launch `CCIScovery.Web` in `Development` or check `Logging:FileDirectory` in gitignored `appsettings.Local.json`. |

---

## Recover

### Resetting a broken local development database

Local development data is fully reproducible from migrations and `DemoDataSeeder`:

```powershell
dotnet ef database drop --project src/CCIScovery.Web --force
dotnet ef database update --project src/CCIScovery.Web
```

Then start the app once in `Development` to re-run `DemoDataSeeder`.

### Rolling back a bad local migration (before pushing to shared branches)

```powershell
dotnet ef database update <PreviousMigrationName> --project src/CCIScovery.Web
dotnet ef migrations remove --project src/CCIScovery.Web
```

Never remove a migration that has already been merged to `dev` or `prod`; create a forward corrective migration instead. For repository, DbContext, or CI recovery questions, contact Alex Berin (`@alxxrzfyr`).
