# Azure App Service & Azure SQL Deployment Guide

> **At a Glance — Cloud Stack, Ownership & Required Environment Variables**
>
> | Component | Azure Service / Config | Free-Tier / Cost Guardrail | Owner |
> | --- | --- | --- | --- |
> | **Web App** | Azure App Service (`.NET 10 LTS`, Linux recommended) | **`F1` Free** (60 CPU-min/day, 1 GB RAM, `$0`/mo) | Charles Galano (Portal), Alex Berin (CI/CD) |
> | **Database** | Azure SQL Database (`CCIScoveryDb`) | **Free SQL Database offer** (auto-pause enabled) | Charles Galano (with optional assist from Levy) |
> | **Runtime Uploads** | Azure Blob Storage (private container `uploads`) | **12-mo Free Tier: `Standard` + `LRS` + `Hot`** (5 GB, 20k reads, 10k writes/mo) | Charles Galano |
> | **Local / Defense Fallback** | `MSSQLLocalDB` + local disk (`wwwroot/uploads/posters`, `App_Data/profiles`) | Zero cloud dependency; empty `Uploads:BlobConnectionString` | All developers |
>
> **Core App Service Variables (Linux uses `__`):**
> - **Connection string (`SQLAzure`):** `DefaultConnection` (`ConnectionStrings__DefaultConnection`)
> - **Startup & Bootstrap:** `Database__AutoMigrate=true`, `Database__SeedOrganizations=true`, `Database__BootstrapAdminEmail`, `Database__BootstrapAdminPassword`, `Database__BootstrapAdminFullName`
> - **Optional Showcase Events:** `Database__SeedSampleEvents=true` (seeds 8 sample events (including 2 re-dated today check-in events) using bootstrap admin)
> - **Uploads & Hosting:** `Uploads__BlobConnectionString`, `Uploads__BlobContainer=uploads`, `Logging__DisableFileSink=true`, `AllowedHosts=<your-app-name>.azurewebsites.net`
> - **Never set in Production:** Keep `Database__SeedDemoData` unset/`false` (`DatabaseInitializer` refuses demo passwords outside `Development`/`Testing`).
>
> **GitHub Actions (`deploy-azure.yml`) Config:**
> - **Variables:** `AZURE_WEBAPP_NAME` (required), `AZURE_WEBAPP_URL` (optional smoke-test override)
> - **Secrets:** OIDC preferred (`AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`) or fallback (`AZURE_WEBAPP_PUBLISH_PROFILE`)

---

CCIScovery is designed to run **all-in-one on Microsoft Azure** (**Azure App Service** + **Azure SQL Database** + **Azure Blob Storage**) for live cloud hosting, while keeping **SQL Server LocalDB** as a zero-config local development environment and offline defense fallback.

- **No Vercel or Cloudflare required:** Azure App Service hosts the `.NET 10` ASP.NET Core MVC web app directly on `https://<app-name>.azurewebsites.net` with managed HTTPS.
- **No SSMS required to run the app:** Your app connects directly to Azure SQL Database using an environment variable. SSMS (or Azure Portal Query Editor) is only an optional viewer for inspecting tables.
- **Role split for cloud setup:**
  - **Charles Galano** (with optional assist from **Levy Delos Reyes**) owns the **Azure account** (**Parts 1, 1B, 2, 4 & 5**): creating Azure SQL Server + `CCIScoveryDb`, configuring the firewall, creating the Azure Blob Storage account (`Standard` / `LRS` / `Hot`), creating the Azure App Service + pasting environment variables in Azure Portal, and sharing the App Service name + Publish Profile/OIDC details **privately** (never in Git) with Alex.
  - **Alex Berin (`@alxxrzfyr`)** owns **Part 3** (GitHub Actions CI/CD, adding `AZURE_WEBAPP_NAME` / OIDC / `AZURE_WEBAPP_PUBLISH_PROFILE` to GitHub Settings, and triggering `prod` deployments).
  - **Daily AI coding safety:** Developers always develop locally against `MSSQLLocalDB` so coding agents never touch live Azure SQL data.

---

## Architecture overview

```text
Student / Org / Admin Browser
        │
        ▼ (HTTPS)
Azure App Service (.NET 10)  ──► ForwardedHeaders + ASP.NET Core MVC
        │                 │
        │                 └──► (Uploads__BlobConnectionString + 48 MB cache)
        │                      Azure Blob Storage (Free Tier: 5 GB LRS Hot, private container `uploads`)
        ▼ (ConnectionStrings__DefaultConnection env var + EnableRetryOnFailure)
Azure SQL Database (CCIScoveryDb)
        ▲
        │ (Optional viewer only: Firewall IP allowed)
Azure Portal Query Editor / SSMS / Visual Studio SQL Object Explorer
```

Local fallback uses the exact same codebase with `Server=(localdb)\mssqllocaldb` from [`src/CCIScovery.Web/appsettings.json`](../src/CCIScovery.Web/appsettings.json).

---

## Part 1: Create Azure SQL Server & Database

In the [Azure Portal](https://portal.azure.com/) under your **Azure for Students** subscription:

1. Create a **Resource Group** (for example `rg-cciscovery`, region **Southeast Asia** or **East Asia**).
2. Create an **Azure SQL Database**:
   - **Database name:** `CCIScoveryDb`
   - **Server:** Create new server (for example `sql-cciscovery-<unique>`), choose **Use SQL authentication**, and save your **Server admin login** and **Password** in a safe password manager (never commit them to Git).
   - **Compute + storage:** Select the **Free SQL Database offer** (General Purpose Serverless with auto-pause enabled, configured to **Auto-pause / stop** when the free monthly vCore-seconds or storage limit is reached so your `$100` Azure for Students credits are never charged).
3. Open your new **SQL server** → **Security → Networking**:
   - Under **Public network access**, choose **Selected networks**.
   - Check **Allow Azure services and resources to access this server** (required so Azure App Service can connect).
   - Click **+ Add your client IPv4 address** if you want to inspect the database from your laptop using SSMS or Visual Studio.
   - Click **Save**.
4. Open **CCIScoveryDb → Settings → Connection strings → ADO.NET (SQL authentication)** and copy the connection string (replace `{your_password}` with your SQL admin password).
5. *(Optional local verification by Charles before App Service is ready)* Copy [`src/CCIScovery.Web/appsettings.Example.json`](../src/CCIScovery.Web/appsettings.Example.json) to `src/CCIScovery.Web/appsettings.Local.json` (gitignored), paste the Azure SQL connection string there, and run `dotnet ef database update --project src/CCIScovery.Web` to push the baseline tables to Azure SQL. Delete or revert `appsettings.Local.json` back to LocalDB afterward, and send the connection string **privately** to Alex for Part 2.

---

## Part 1B: Create Azure Blob Storage Account (Free Tier LRS Hot)

Runtime image uploads (event posters, organization logos, and student profile photos) are stored in a **private** Azure Blob Storage container so uploads survive Azure App Service Run-From-Package deployments and stay off the Azure SQL Database quota.

Under **Azure for Students**, Blob Storage includes a **12-month Free Tier**: **5 GB** capacity, **20,000 Read ops/month**, and **10,000 Write ops/month** at **`$0`/month** when configured strictly as **Standard + LRS + Hot**.

1. In your existing Resource Group (`rg-cciscovery`, same region as your Web App), create a **Storage account**:
   - **Storage account name:** globally unique lowercase alphanumeric name (for example `stcciscovery2026`).
   - **Performance:** **`Standard`** *(do NOT pick Premium)*.
   - **Redundancy:** **`Locally-redundant storage (LRS)`** *(Azure defaults to GRS — switch it to LRS so it stays on the free tier)*.
2. On the **Advanced** tab:
   - **Access tier:** **`Hot`**.
   - **Allow enabling anonymous access on individual containers:** **Unchecked** *(keep all blobs private; CCIScovery streams images through MVC with RBAC, ETag/304, and magic-byte validation)*.
   - **Enable hierarchical namespace (Data Lake Gen2):** **Unchecked**.
3. On the **Data protection** tab:
   - **Uncheck** soft delete for blobs/containers/file shares and blob versioning so replaced photos do not consume extra free-tier quota or write operations.
4. Create the storage account, open **Data storage → Containers**, and click **+ Container**:
   - **Name:** `uploads`
   - **Anonymous access level:** `Private (no anonymous access)`
5. Open **Security + networking → Access keys**, copy **Connection string** (Key 1), and paste it into Azure App Service environment variables in Part 2 (`Uploads__BlobConnectionString`). Never commit the connection string to Git.

> [!TIP]
> CCIScovery keeps a bounded 48 MB in-memory cache (`BlobUploadStore`), serves immutable GUID event posters with `Cache-Control: public, max-age=31536000, immutable`, and uses `ETag`/`304 Not Modified` for profile images—keeping monthly Blob read operations tiny and well inside the 20,000 free reads/month limit. When `Uploads__BlobConnectionString` is left empty locally, the app automatically falls back to local disk (`wwwroot/uploads/posters` and `App_Data/profiles`).

---

## Part 2: Create Azure App Service & Configure Environment Variables

1. In the same Resource Group, create a **Web App** (Azure App Service):
   - **Name:** `cciscovery` (or `cciscovery-pup` if taken — your URL will be `https://<name>.azurewebsites.net`)
   - **Publish:** `Code`
   - **Runtime stack:** `.NET 10 (LTS)`
   - **Operating System:** `Linux` (recommended for Azure for Students) or `Windows`
   - **Pricing plan:** **`F1` Free** (60 CPU-minutes/day, 1 GB RAM, `$0`/month — recommended to preserve your `$100` Azure for Students credits). Because `F1` has no Always-On and Azure SQL Free auto-pauses when idle, open the live URL 1–2 minutes before a demo to warm it up.
2. Open the **Web App → Settings → Environment variables**.
3. Under **Connection strings**, add:
   - **Name:** `DefaultConnection`
   - **Value:** Your Azure SQL ADO.NET connection string (`Server=tcp:<server>.database.windows.net,1433;Initial Catalog=CCIScoveryDb;Persist Security Info=False;User ID=<user>;Password=<password>;MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;`)
   - **Type:** `SQLAzure`
4. Under **App settings**, add the following variables (use `__` double underscores on Linux App Service; `:` also works on Windows):

| Key | Value | Purpose |
| --- | --- | --- |
| `Database__AutoMigrate` | `true` | Automatically applies EF Core migrations to Azure SQL on startup |
| `Database__SeedOrganizations` | `true` | Populates the 8 canonical PUP CCIS organizations (`AWSCC`, `GDG`, `ASCII`, `IBITS`, `TPG`, `MCC`, `JBECP`, `CNCP`) without demo passwords |
| `Database__SeedSampleEvents` | `true` *(optional)* | Seeds 8 PUP CCIS showcase events (7 approved including 2 today check-in events that re-date on startup and keep registration open until they end + 1 pending review) using your bootstrap Administrator account (no demo credentials) |
| `Database__BootstrapAdminEmail` | `<your-admin-email>` | Creates your initial `Administrator` account on first boot |
| `Database__BootstrapAdminPassword` | `<strong-password>` | Initial password (min 8 chars, upper, lower, digit, symbol) |
| `Database__BootstrapAdminFullName` | `CCIScovery Administrator` | Display name for the initial Administrator account |
| `Logging__DisableFileSink` | `true` | Avoids writing to a read-only `logs/` directory when deployed via Run-From-Package; `WEBSITE_INSTANCE_ID` also auto-disables the file sink so logs stream to Azure Log Stream |
| `Uploads__BlobConnectionString` | `<storage-connection-string>` | Connects `PosterStorage` and `ProfileImages` to your private Azure Blob Storage container (`Standard` / `LRS` / `Hot` free tier) so uploads persist across redeploys |
| `Uploads__BlobContainer` | `uploads` | Private Azure Blob container holding `posters/` and `profiles/` blobs (defaults to `uploads`) |
| `AllowedHosts` | `<your-app-name>.azurewebsites.net` | Optional on Azure App Service: the app automatically allows the platform-assigned `WEBSITE_HOSTNAME`. Set this explicitly when using a custom domain or when you want the full allow-list visible in App Service settings |

> [!IMPORTANT]
> Keep `Database__SeedDemoData` unset (or `false`). `DatabaseInitializer` refuses demo password seeding outside `Development` and `Testing`.
>
> [!NOTE]
> **Data Protection & HSTS:** `AddDataProtection().SetApplicationName("CCIScovery")` persists keys to `%HOME%/ASP.NET/DataProtection-Keys` across recycles and scale-out within a single App Service slot, but keys are not shared across deployment slot swaps unless external key storage (Azure Blob + Key Vault) is configured. `Security:HstsIncludeSubDomains` and `Security:HstsPreload` default to `false` so sibling subdomains are not affected unless explicitly opted in.

5. Click **Apply** and **Confirm** to save environment variables.

---

## Part 3: Deploy CCIScovery to Azure App Service

### Option A: GitHub Actions (`deploy-azure.yml`, OIDC-first with Publish Profile fallback)

The repository includes [`.github/workflows/deploy-azure.yml`](../.github/workflows/deploy-azure.yml), configured for pushes to `prod` and manual **Run workflow** dispatch with the `production` environment. Before deploying, it runs static verification (`dotnet csharpier check`, Release build `/warnaserror`, NuGet vulnerability scan, `verify-docs.mjs`) and all 312 NUnit tests (`dotnet test`), then runs post-deploy dynamic smoke checks (`/health`, `/`, `/Events`, `/Admin` auth redirect, security headers, and HTTPS redirection):

1. **Required variable:** In GitHub → **Repository Settings → Secrets and variables → Actions → Variables**, add `AZURE_WEBAPP_NAME` = your App Service name (for example `cciscovery`). Optionally add `AZURE_WEBAPP_URL` if your App Service uses a regional or custom hostname.
2. **Preferred auth (OIDC federated credentials):** Create a Microsoft Entra App Registration / Managed Identity with a federated credential for your GitHub repository (`environment:production`), grant it **Website Contributor** on the App Service, and add `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, and `AZURE_SUBSCRIPTION_ID` under **Actions → Secrets**.
3. **Fallback auth (Publish Profile):** If OIDC secrets are not configured yet, add `AZURE_WEBAPP_PUBLISH_PROFILE` under **Actions → Secrets**; the workflow uses OIDC automatically whenever all three OIDC secrets are present and falls back to `AZURE_WEBAPP_PUBLISH_PROFILE` otherwise.
4. In GitHub → **Actions → `deploy-azure` → Run workflow** (or push/merge to `prod`), choose the target branch and run.

### Option B: Visual Studio Publish

Right-click `CCIScovery.Web` in Solution Explorer → **Publish…** → **Azure** → **Azure App Service** → select your Web App → **Publish**.

---

## Part 4: Verify the Cloud Deployment

1. Open `https://<your-app-name>.azurewebsites.net/health` and confirm HTTP `200` with `"status":"Healthy"` and a `"checks"` entry containing `"name":"database","status":"Healthy"`.
2. Open `/Auth/Login` and sign in with your `BootstrapAdminEmail` and `BootstrapAdminPassword`.
3. Open `/Admin` and `/Admin/Organizations` to confirm the Administrator dashboard and seeded CCIS organizations load.
4. Open `/Events` in a separate guest/incognito browser window to confirm public discovery and the verified organization filter list load (signed-in Admins and Organizations are separated into their own workspaces).
5. *(When `Uploads__BlobConnectionString` is configured)* Upload an event poster or organization logo, confirm the image renders via `/uploads/posters/...` or `/Organizations/{id}/Logo`, and verify the corresponding blob appears under `posters/` or `profiles/` in your private `uploads` Azure Blob Storage container.

---

## Part 5: Inspecting Azure SQL Database (Beginner Guide)

Your application **already connects directly to Azure SQL**. You only need a viewer if you want to browse tables or run SQL queries:

### Easiest (No install): Azure Portal Query Editor

1. Open Azure Portal → **CCIScoveryDb → Query editor (preview)**.
2. Sign in with your SQL Server admin login and password.
3. Run `SELECT OrganizationId, ShortCode, Name, Status FROM Organizations;` or inspect `AspNetUsers` and `Events`.

### Using SSMS (SQL Server Management Studio)

1. Open **SSMS** → **Connect to Server**.
2. Set:
   - **Server type:** `Database Engine`
   - **Server name:** `<your-server>.database.windows.net`
   - **Authentication:** `SQL Server Authentication`
   - **Login / Password:** your Azure SQL Server admin credentials
   - **Encrypt:** `Mandatory` (default in modern SSMS)
3. Under **Connection Properties → Connect to database**, type `CCIScoveryDb` (or select it after connecting).
4. If SSMS reports a firewall error, click **Sign in** in the SSMS firewall prompt or add your current IP in **Azure Portal → SQL Server → Networking**.

---

## Part 6: LocalDB Fallback (Offline Demo & Daily Development)

Because `appsettings.json` keeps `Server=(localdb)\mssqllocaldb` and `appsettings.Development.json` enables `AutoMigrate` + `SeedDemoData`:

- **Daily development (Alex, Levy, Charles):** Run `dotnet run --project src/CCIScovery.Web` or press **F5** in Visual Studio. Everything runs against LocalDB with zero cloud dependency.
- **Offline defense fallback:** If campus internet or Azure is unavailable during the COMP 019 presentation:
  1. Start LocalDB (`sqllocaldb start MSSQLLocalDB`).
  2. Run `dotnet run --project src/CCIScovery.Web` (uses `Development` + LocalDB seeded data).
  3. Present on `http://localhost:5233` with zero code or config changes required.
