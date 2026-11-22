# Architecture

## Overview

CCIScovery is a single-deployable **ASP.NET Core MVC (.NET 10.0 LTS)** web application backed by **Microsoft SQL Server** through **Entity Framework Core (Code-First)**. Rather than grouping code into wide horizontal `Controllers/`, `Services/`, and `Views/` folders, the application uses **Vertical Slice Architecture**: every user-facing feature owns its controller, query or command handler, view models, and Razor views inside `src/CCIScovery.Web/Features/<FeatureName>/`.

Three roles share one application (`Student`, `Organization`, and `Administrator`), and their navigation, actions, and access rights are enforced centrally through ASP.NET Core Identity and named authorization policies.

```mermaid
flowchart LR
    Browser["Browser (Bootstrap 5 + Razor)"] --> MVC["ASP.NET Core MVC Pipeline"]
    MVC --> Sec["SecurityHeaders + Antiforgery + Identity Auth"]
    Sec --> Slice["Features/<Slice> (Controller + Query/Command + View)"]
    Slice --> Db["AppDbContext (EF Core Code-First)"]
    Db --> Sql["Microsoft SQL Server (LocalDB / SQL Server)"]
    MVC --> Logs["Serilog Daily Rolling Logs (logs/)"]
    MVC --> Health["GET /health (DB readiness probe)"]
```

## Boundaries and state

### Ownership and dependency direction

- **`Domain/`** holds shared domain entities (`ApplicationUser`, `Organization`, `Event`, `Registration`, `Bookmark`) and enums (`AppRoles`, `AppPolicies`, `OrganizationStatus`, `EventStatus`, `EventCategory`, `EventType`, `RegistrationStatus`, `AttendanceStatus`). It has no dependency on `Features/` or HTTP concerns.
- **`Infrastructure/`** owns persistence (`AppDbContext`, per-entity `IEntityTypeConfiguration<T>` classes, SQL Server migrations, `DemoDataSeeder`, `DatabaseInitializer`), Razor feature view discovery (`FeatureViewLocationExpander`), strongly-typed configuration options (`DatabaseOptions`, `FileLoggingOptions`), security headers (`SecurityHeadersMiddleware`), structured health JSON output (`HealthResponseWriter`), and log directory resolution (`LogDirectoryResolver`).
- **`Features/`** holds self-contained vertical slices. Slices depend on `Domain/` and `Infrastructure/Data/AppDbContext`, never directly on another slice's controller or view models.
- **`Features/Shared/`** provides only the site layout (`_Layout.cshtml`), validation partials, and error handling (`ErrorController`, `Error.cshtml`).

### State lifecycles

1. **Organization lifecycle (`OrganizationStatus`)**: `Pending` → `Verified` (by `Administrator`) → `Suspended` (optional moderation). Only `Verified` organizations appear in the discovery filter and are allowed to publish events.
2. **Event lifecycle (`EventStatus`)**: `Draft` → `PendingApproval` (submitted by `Organization`) → `Approved` or `Rejected` (reviewed by `Administrator`) → `Cancelled` or `Completed`. Public discovery (`GET /`, `GET /Events`, `GET /Events/Details/{id}`) queries strictly `Status == EventStatus.Approved`; unapproved events return `404 Not Found`.
3. **Registration lifecycle (`RegistrationStatus` & `AttendanceStatus`)**: A student registration starts as `Status = Confirmed` and `AttendanceStatus = Pending` with a unique cryptographic `CheckInToken`. Students may cancel (`RegistrationStatus.Cancelled`), freeing the seat; organizers mark attendance `Present` upon valid QR check-in.

### Public contracts and security boundaries

- **Authentication**: Cookie-based ASP.NET Core Identity (`HttpOnly`, `SameSite=Lax`, `SecurePolicy=SameAsRequest`, 8-hour sliding expiration, lockout after 5 failed attempts). Public registration (`POST /Auth/Register`) unconditionally assigns `AppRoles.Student` and ignores any supplied role fields.
- **Authorization**: Named policies in `AppPolicies` (`RequireStudent`, `RequireOrganization`, `RequireAdministrator`, `RequireOrganizerOrAdmin`). Anonymous access to protected pages redirects to `/Auth/Login`; authenticated users without the required role receive `403 Forbidden` via `/Auth/AccessDenied`.
- **Input and transport safety**: All state-changing POST forms enforce `[ValidateAntiForgeryToken]`, login redirects are guarded with `Url.IsLocalUrl`, external map links are rendered only when starting with `https://`, and `SecurityHeadersMiddleware` emits `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`, and `Permissions-Policy`.
- **Health endpoint**: `GET /health` returns JSON `{ status, timestampUtc, checks }` with an EF Core database connectivity check (HTTP `200` when healthy, `503` when unhealthy).

## Principles

- **Complete lifecycle over feature bloat**: Prioritize `Publish → Approve → Discover → Register → Check in` before adding enhancements.
- **Database enforces core invariants**: Duplicate registration prevention (`UNIQUE(UserId, EventId)`), unique bookmarks, unique QR `CheckInToken`, unique organization `ShortCode`, and explicit `Restrict`/`Cascade`/`SetNull` foreign-key behaviors live in SQL constraints, not only in C# checks.
- **Subtract before adding**: Use built-in ASP.NET Core MVC, EF Core, Identity, Bootstrap 5, and `TimeProvider` rather than extra mediator or repository wrapper layers.
- **Zero-warning strict builds and automated formatting**: Both projects compile with `TreatWarningsAsErrors`, `AnalysisLevel=latest-recommended`, C# 14 (`LangVersion=14`), Central Package Management (`Directory.Packages.props`), and CSharpier (`dotnet csharpier check .`).
- **Bound queries by default**: Public listings paginate (`PageSize = 12`), use `AsNoTracking()`, and project registration counts in SQL to avoid N+1 queries.

## Vocabulary

- **Vertical slice**: A cohesive feature directory under `src/CCIScovery.Web/Features/<Feature>/` containing the controller, query/command handlers, view models, and Razor views for one user capability.
- **Tracer bullet**: The first live end-to-end vertical slice (`Features/Events`) that proves database migrations, seeding, routing, Razor view discovery, authentication cookies, and integration tests from clean state before the team fans out.
- **CCIS organization**: A recognized student technology organization under PUP CCIS (for example AWSCC, GDG, ASCII, IBITS, TPG, MCC, JBECP, CNCP) represented by an `Organization` record.
- **Check-in token**: A unique, opaque random hex string stored on `Registration.CheckInToken` and encoded in a student's event attendance QR code without exposing personal data.

## Decisions

Accepted ADRs live in [`decisions/`](decisions/README.md):

- [ADR 0001: Vertical Slice Architecture inside ASP.NET Core MVC](decisions/0001-vertical-slice-architecture.md) (Accepted)
- [ADR 0002: ASP.NET Core Identity with EF Core Code-First on SQL Server](decisions/0002-aspnet-core-identity-with-ef-core-sql-server.md) (Accepted)
- [ADR 0003: .NET 10 LTS, Bootstrap 5, Serilog File Logging, and CSharpier](decisions/0003-net10-lts-bootstrap5-and-serilog-file-logging.md) (Accepted)
