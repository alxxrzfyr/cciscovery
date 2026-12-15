# ADR 0005: Azure Blob Storage (Free Tier LRS Hot) for Runtime Uploads

- **Status:** Accepted
- **Date:** 2026-12-15
- **Deciders:** CCIScovery Team (AppDev Group, COMP 019)

## Context

CCIScovery accepts three kinds of runtime image uploads (all PNG, JPEG, or WebP up to 5 MB, validated by extension, declared MIME type, and file-signature magic bytes):

1. Event posters (`PosterStorage`, URL path `/uploads/posters/<guid>.<ext>`)
2. Organization logos (`ProfileImages`, served via `/Organizations/Logo`, `/Organizations/{id}/Logo`, and `/Profile/Logos/{id}`)
3. Student profile photos (`ProfileImages`, served via `/Profile/Photo`)

When deployed to Azure App Service via Run-From-Package (`WEBSITE_RUN_FROM_PACKAGE=1`), the deployed web root (`wwwroot/`) and content root (`App_Data/`) are read-only or replaced on every deployment. Persisting runtime image binaries inside SQL Server would bloat the Azure SQL Free Database offer, while writing directly into the deployment folder fails or loses uploads on redeploy.

At the same time, local development (`MSSQLLocalDB`), xUnit integration tests, and the offline defense fallback must continue working with zero internet dependency.

## Decision

Add the official **`Azure.Storage.Blobs`** NuGet package (pinned centrally in `Directory.Packages.props`) and introduce a dual-mode upload helper (`Helpers/BlobUploadStore.cs`) shared by `PosterStorage` and `ProfileImages`:

- **Cloud mode (`Uploads:BlobConnectionString` set):** Store uploads in a single **private** Azure Blob Storage container (`Uploads:BlobContainer`, default `uploads`) configured on the **Azure for Students Free Tier** (`Standard` performance, `LRS` redundancy, `Hot` access tier: 5 GB storage, 20,000 reads/month, 10,000 writes/month for 12 months):
  - Posters live at `posters/<guid>.<ext>` and are served through `/uploads/posters/{fileName}` with `Cache-Control: public, max-age=31536000, immutable`.
  - Profile images live at `profiles/org-{id}.image` and `profiles/student-{id}.image` and remain gated by existing MVC RBAC and verification checks (`Pending`/`Suspended` organization logos and private student photos never become publicly addressable via anonymous container URLs).
  - A bounded 48 MB in-memory cache (`MemoryCache` with explicit byte sizing), HTTP `ETag`/`304 Not Modified` revalidation, and a single prefix-list warm-up for `profiles/` keep monthly Blob read operations minimal and well within the 20,000-read free tier.
- **Local / offline / test mode (`Uploads:BlobConnectionString` empty):** `PosterStorage` and `ProfileImages` automatically fall back to local filesystem directories (`wwwroot/uploads/posters` and `App_Data/profiles`) with zero Azure SDK network calls.
- **Database schema unchanged:** The 5-table MVP schema (`AspNetUsers`, `Organizations`, `Events`, `Registrations`, `Bookmarks`) stays untouched; `Events.PosterPath` continues storing `/uploads/posters/<guid>.<ext>`.

## Consequences

- **Positive:** Uploads survive Azure App Service deployments and restarts, stay off the Azure SQL Database quota, preserve private RBAC boundaries, and keep Azure for Students billing at `$0/month` within the 5 GB LRS Hot free tier.
- **Positive:** Local `MSSQLLocalDB` development, offline COMP 019 defense fallback, and automated tests require zero cloud configuration or internet connectivity.
- **Tradeoff:** Adds `Azure.Storage.Blobs` as a managed package dependency, tracked centrally in `Directory.Packages.props` and audited by `dotnet list package --vulnerable --include-transitive`.
- **Tradeoff:** If the app ever scales out to multiple App Service instances, each instance keeps its own 48 MB in-memory cache (sliding expiration 30 minutes) until a shared cache or CDN is introduced.

## Verification

- `dotnet restore`, `dotnet list CCIScovery.sln package --vulnerable --include-transitive`, `dotnet csharpier check .`, `dotnet build CCIScovery.sln --configuration Release /warnaserror`, `dotnet test CCIScovery.sln --no-build --configuration Release`, and `node scripts/verify-docs.mjs` all pass.
