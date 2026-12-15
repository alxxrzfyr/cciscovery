# Architecture

## At a glance

| Aspect | Live implementation (`src/CCIScovery.Web/`) |
| --- | --- |
| **Runtime & pattern** | Single-deployable **ASP.NET Core MVC (.NET 10 LTS, C# 14)** monolith; `sealed` controllers query `AppDbContext` directly (no `Services/`, `Repositories/`, or `MediatR`) |
| **Roles & policies** | 3 Identity roles (`Student`, `Organization`, `Administrator`) enforced via `AppPolicies` (`RequireStudent`, `RequireOrganization`, `RequireAdministrator`) |
| **Database** | **EF Core 10 Code-First** on **Azure SQL Database** (cloud) / **SQL Server LocalDB** (offline fallback); 5 core tables (`AspNetUsers`, `Organizations`, `Events`, `Registrations`, `Bookmarks`) |
| **Upload storage** | `PosterStorage` & `ProfileImages` over `BlobUploadStore` (48 MB `MemoryCache` + `ETag`/`304` validation) backed by **Azure Blob Storage** (Free Tier LRS Hot, private `uploads` container) or local disk fallback (`wwwroot/uploads/posters`, `App_Data/profiles`) |
| **Realtime & health** | `LiveController` + `LiveUpdateTracker` (`/live/stream` SSE, `/live/notifications` with zero PII) and `GET /health` DB readiness probe |
| **Observability & security** | `Serilog` (console + 14-day rolling `logs/` locally), `SecurityHeadersMiddleware` (strict CSP), 5-attempt lockout, `[ValidateAntiForgeryToken]`, and `RateLimiter` |

## Overview

CCIScovery is a single-deployable **ASP.NET Core MVC (.NET 10.0 LTS)** web application backed by **Microsoft SQL Server** (**Azure SQL Database** in cloud production, with **SQL Server LocalDB** for local development and offline fallback) through **Entity Framework Core (Code-First)**. The application follows standard ASP.NET Core MVC conventions with `Controllers/`, `Models/`, `Views/`, `Data/`, and `Helpers/` inside `src/CCIScovery.Web/`.

Three roles share one application (`Student`, `Organization`, and `Administrator`), and their navigation, actions, and access rights are enforced centrally through ASP.NET Core Identity and named authorization policies.

```mermaid
flowchart TD
    subgraph ClientEdge["1. Client & Host Edge"]
        Browser["Client Browser — Razor Views, Bootstrap 5, Vanilla JS SSE"]
        Host["Host — Azure App Service HTTPS / Local Kestrel (Server header disabled)"]

        Browser -->|"HTTPS + SSE (/live/stream)"| Host
    end

    subgraph SecurityPipeline["2. Security & Identity Pipeline"]
        EdgeSec["ForwardedHeaders & SecurityHeadersMiddleware — Strict CSP, HSTS, Response Compression"]
        IdentitySec["Identity, Policies & RateLimiter — Cookie Auth, 5-Attempt Lockout, Role Policies, ValidateAntiForgeryToken"]

        EdgeSec -->|"Authenticates, authorizes & rate-limits"| IdentitySec
    end

    subgraph ApplicationLayer["3. Application Layer (src/CCIScovery.Web)"]
        Controllers["11 Sealed MVC Controllers — Events, Auth, Registrations, Bookmarks, Attendance, Organizations, Admin, Profile, Live, Info, Error"]
        LiveTracker["LiveUpdateTracker & OutputCache — Scope Versions, SSE Signals, PublicAnonymous Cache"]
        HealthEndpoint["GET /health — CachedDatabaseHealthCheck & HealthResponseWriter"]

        Controllers <-->|"Pulses & waits on state"| LiveTracker
    end

    subgraph PersistenceObs["4. Data, Uploads & Observability"]
        EfCore["AppDbContext — EF Core 10 Code-First + SQL Retry (Pool 128)"]
        SqlDb["Azure SQL Database / LocalDB — 5 Core Tables: AspNetUsers, Organizations, Events, Registrations, Bookmarks"]
        BlobStore["PosterStorage & ProfileImages -> BlobUploadStore — 48 MB MemoryCache + ETag / 304 Validation"]
        UploadStorage["Azure Blob Storage (LRS Hot, private uploads) / Local Disk Fallback"]
        Serilog["Serilog — Console / Azure Monitor & 14-Day Rolling logs/ (Local)"]

        EfCore -->|"T-SQL + relational constraints"| SqlDb
        BlobStore -->|"Streams or falls back"| UploadStorage
    end

    Host -->|"TLS-terminated HTTP"| EdgeSec
    IdentitySec -->|"Authorized route dispatch"| Controllers
    IdentitySec -->|"Rate-limited health probe"| HealthEndpoint
    HealthEndpoint -->|"10s cached CanConnectAsync"| EfCore
    Controllers -->|"AsNoTracking projections & writes"| EfCore
    Controllers -->|"Posters, logos & avatars"| BlobStore
    Controllers -->|"Structured request & audit logs"| Serilog
```

## Boundaries and state

### Ownership and dependency direction

| Folder | Owns | Boundary rule |
| --- | --- | --- |
| `Models/` | Entities (`ApplicationUser`, `Organization`, `Event`, `Registration`, `Bookmark`), `Enums/`, `ViewModels/` | Zero dependencies on `Controllers/` or HTTP types; ViewModels are `sealed`. |
| `Data/` | `AppDbContext`, SQL Server migrations, `DatabaseInitializer`, `DemoDataSeeder` | Owns persistence & schema constraints; 5-table baseline locked without explicit schema approval. |
| `Helpers/` | Domain calculators, time/enum helpers, `BlobUploadStore`, `LiveUpdateTracker`, middleware & health writers | Pure calculators and cross-cutting infrastructure only; no business-entity CRUD ownership. |
| `Controllers/` | 11 `sealed` MVC controllers (`Admin`, `Attendance`, `Auth`, `Bookmarks`, `Error`, `Events`, `Info`, `Live`, `Organizations`, `Profile`, `Registrations`) | Uses `AppDbContext` directly; enforces `[Authorize]`, ownership checks, and `[ValidateAntiForgeryToken]`. |
| `Views/` | Feature Razor views (`Views/<Controller>/`) and shared shell (`Views/Shared/_Layout.cshtml`) | Server-rendered HTML with bundled Bootstrap 5, plain CSS, vanilla JS, and self-hosted SVGs only. |

- **`Models/`** holds shared domain entities (`ApplicationUser`, `Organization`, `Event`, `Registration`, `Bookmark`), `Models/Enums/` (`AppRoles`, `AppPolicies`, `EventCategory`, `EventType`, `EventStatus`, `OrganizationStatus`, `RegistrationStatus`, `AttendanceStatus`), and `sealed` `Models/ViewModels/`. Entities have no dependency on `Controllers/` or HTTP concerns.
- **`Data/`** owns persistence (`AppDbContext` with consolidated `OnModelCreating` configurations, SQL Server migrations, `DemoDataSeeder`, `DatabaseInitializer`).
- **`Helpers/`** provides shared utilities and cross-cutting plumbing (`EventCapacityCalculator`, `ScheduleConflictDetector`, `PhilippineTime`, `EnumExtensions`, `DatabaseOptions`, `FileLoggingOptions`, `BlobUploadStore`, `PosterStorage`, `ProfileImages`, `LiveUpdateTracker`, `RoleRevocationTracker`, `UnknownAccountLockoutTracker`, `SecurityHeadersMiddleware`, `HealthResponseWriter`, `CachedDatabaseHealthCheck`, `LogDirectoryResolver`, `AnonymousPublicOutputCachePolicy`, `NoStoreAuthenticatedFilter`, `CacheKeys`).
- **`Controllers/` and `Views/`** handle HTTP routing, authorization, queries/mutations, and Razor rendering, using `Views/Shared/` (`_Layout.cshtml`, `_AppNavigation.cshtml`, `_AdminNavigation.cshtml`, `_PublicHeader.cshtml`, `_FlashToasts.cshtml`, `_Pagination.cshtml`, `_BrandMark.cshtml`, `_EventIcon.cshtml`, `_EventPoster.cshtml`, `_ProfileImage.cshtml`, `_AuthLoginShowcase.cshtml`, `_AuthRegisterShowcase.cshtml`, `_ValidationScriptsPartial.cshtml`, `Error.cshtml`, `RateLimited.cshtml`) for the shared shell.

### State lifecycles

1. **Organization lifecycle (`OrganizationStatus`)**: Organizations self-register publicly via `POST /Auth/RegisterOrganization` as `Pending`, landing on a dedicated administrator-review onboarding screen on `GET /Organizations/Manage` until an `Administrator` reviews them in real time to approve (`Pending` → `Verified`) or reject (`Pending` → `Suspended`). Verified organizations unlock the full organizer workspace, appear in the discovery filter, expose public profile and approved event feed pages (`GET /Organizations/{id}` and `GET /Organizations/{id}/Logo`), and are allowed to submit events for approval; `Suspended` organizations see a clear inactive status screen.
2. **Event lifecycle (`EventStatus`)**: `Draft` → `PendingApproval` (submitted by `Organization`) → `Approved` or `Rejected` (reviewed by `Administrator`) → `Cancelled` or `Completed`. Public discovery (`GET /`, `GET /Events`, `GET /Events/Details/{id}`) queries strictly `Status == EventStatus.Approved`; unapproved events return `404 Not Found`.
3. **Registration lifecycle (`RegistrationStatus` & `AttendanceStatus`)**: A student registration starts as `Status = Confirmed` and `AttendanceStatus = Pending` with a unique cryptographic `CheckInToken`. Students may cancel (`RegistrationStatus.Cancelled`), freeing the seat; organizers mark attendance `Present` upon valid QR check-in.

### Public contracts and security boundaries

- **Authentication**: Cookie-based ASP.NET Core Identity (`HttpOnly`, `SameSite=Lax`, `SecurePolicy=Always` in strict HTTPS environments and `SameAsRequest` in Development/Testing, 8-hour sliding expiration with a 24-hour maximum session cap, lockout after 5 failed attempts). Login (`POST /Auth/Login`) is unified across all roles (`Student`, `Organization`, `Administrator`). Student self-registration (`POST /Auth/Register`) unconditionally assigns `AppRoles.Student` and ignores any supplied role fields; organization self-registration (`POST /Auth/RegisterOrganization`) atomically creates a `Pending` `Organization` and an `AppRoles.Organization` account linked to it (with optional logo upload).
- **Authorization**: Named policies in `AppPolicies` (`RequireStudent`, `RequireOrganization`, `RequireAdministrator`). Public `/Events` discovery and details are restricted to guests and students (organizers and administrators are separated into their own workspaces). Anonymous access to protected pages redirects to `/Auth/Login`; authenticated users without the required role receive `403 Forbidden` via `/Auth/AccessDenied`.
- **Input, client-boundary, and transport safety**: All state-changing POST forms enforce `[ValidateAntiForgeryToken]`, login redirects are guarded with `Url.IsLocalUrl`, external map links are rendered only when starting with `https://`, Kestrel disables server fingerprinting (`AddServerHeader = false`), Release builds strip `.pdb` debug symbols (`DebugType=none`), and `SecurityHeadersMiddleware` strips `Server`/`X-Powered-By` and emits strict `Content-Security-Policy` (`default-src 'self'`, `img-src 'self' data: blob:`, `style-src 'self'`, `script-src 'self'`, `font-src 'self'`, `connect-src 'self'`, `manifest-src 'self'`, `form-action 'self'`, `frame-src 'none'`, `worker-src 'none'`, `frame-ancestors 'none'`, `base-uri 'self'`, `object-src 'none'`, plus `upgrade-insecure-requests` over HTTPS in non-Development/non-Testing), `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `X-Permitted-Cross-Domain-Policies: none`, `Referrer-Policy: strict-origin-when-cross-origin`, `Cross-Origin-Opener-Policy: same-origin`, `Cross-Origin-Resource-Policy: same-origin`, and `Permissions-Policy`.
- **Performance and asset frugality**: Public assets use Brotli/Gzip response compression (excluding dynamic HTML over HTTPS to prevent BREACH), immutable long-lived `Cache-Control` for versioned static files and runtime GUID uploads (`ETag`/`304` validation via `BlobUploadStore`), conditional hero font preloading on `/`, `loading="lazy" decoding="async"` on below-the-fold organization marquee logos, `OutputCache` (`PublicAnonymous`) for anonymous discovery, and `AsNoTracking()` SQL projections across read queries.
- **Realtime updates & notifications**: `LiveController` exposes `GET /live/version`, `GET /live/stream` (Server-Sent Events via `LiveUpdateTracker`), and `[Authorize]` `GET /live/notifications`. Notification items are computed per role (`Administrator`, `Organization`, `Student`) via `AsNoTracking()` SQL projections over the existing 5-table schema with zero PII, powering the app-shell notification bell and live toast alerts in `wwwroot/js/site.js`.
- **Health endpoint**: `GET /health` returns JSON `{ status, timestampUtc, checks }` with an EF Core database connectivity check (`CachedDatabaseHealthCheck`, HTTP `200` when healthy, `503` when unhealthy).

## Principles

- **Complete lifecycle over feature bloat**: Prioritize `Publish → Approve → Discover → Register → Check in` before adding enhancements.
- **Database enforces core invariants**: Duplicate registration prevention (`UNIQUE(UserId, EventId)`), unique bookmarks, unique QR `CheckInToken`, unique organization `ShortCode`, and explicit `Restrict`/`Cascade`/`SetNull` foreign-key behaviors live in SQL constraints, not only in C# checks.
- **Subtract before adding**: Use built-in ASP.NET Core MVC, EF Core, Identity, Bootstrap 5, and `TimeProvider` rather than extra mediator or repository wrapper layers.
- **Zero-warning strict builds and automated formatting**: Both projects compile with `TreatWarningsAsErrors`, `AnalysisLevel=latest-recommended`, C# 14 (`LangVersion=14`), Central Package Management (`Directory.Packages.props`), and CSharpier (`dotnet csharpier check .`).
- **Bound queries by default**: Public listings paginate (`PageSize = 12`), use `AsNoTracking()`, and project registration counts in SQL to avoid N+1 queries.

## Vocabulary

- **MVC feature**: A user-facing capability implemented across `Controllers/`, `Models/ViewModels/`, and `Views/<Controller>/` inside `src/CCIScovery.Web/`.
- **Tracer bullet**: The first live end-to-end feature (`EventsController` + `Views/Events/`) that proves database migrations, seeding, routing, Razor view rendering, authentication cookies, and integration tests from clean state before the team fans out.
- **CCIS organization**: A recognized student technology organization under PUP CCIS (for example AWSCC, GDG, ASCII, IBITS, TPG, MCC, JBECP, CNCP) represented by an `Organization` record.
- **Check-in token**: A unique, opaque random hex string stored on `Registration.CheckInToken` and encoded in a student's event attendance QR code without exposing personal data.

## Decisions

Accepted ADRs live in [`decisions/`](decisions/README.md):

- [ADR 0001: Vertical Slice Architecture inside ASP.NET Core MVC](decisions/0001-vertical-slice-architecture.md) (Superseded by ADR 0004)
- [ADR 0002: ASP.NET Core Identity with EF Core Code-First on SQL Server](decisions/0002-aspnet-core-identity-with-ef-core-sql-server.md) (Accepted)
- [ADR 0003: .NET 10 LTS, Bootstrap 5, Serilog File Logging, and CSharpier](decisions/0003-net10-lts-bootstrap5-and-serilog-file-logging.md) (Accepted)
- [ADR 0004: Standard ASP.NET Core MVC Folder Structure](decisions/0004-standard-mvc-folder-structure.md) (Accepted)
- [ADR 0005: Azure Blob Storage (Free Tier LRS Hot) for Runtime Uploads](decisions/0005-azure-blob-storage-for-uploads.md) (Accepted)
- [ADR 0006: Migrate Test Suite to NUnit 4](decisions/0006-nunit-test-framework.md) (Accepted)
