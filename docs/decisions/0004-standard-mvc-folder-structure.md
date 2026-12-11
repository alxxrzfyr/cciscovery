# ADR 0004: Standard ASP.NET Core MVC Folder Structure

- **Status:** Accepted (supersedes [ADR 0001](0001-vertical-slice-architecture.md))
- **Date:** 2026-11-27
- **Deciders:** CCIScovery Team (AppDev Group, COMP 019)

## Context

While [ADR 0001](0001-vertical-slice-architecture.md) introduced `Domain/`, `Features/`, and `Infrastructure/` with a custom `FeatureViewLocationExpander` and per-query handler classes, the extra indirection and folder nesting made the project harder to navigate for a 5-person student team familiar with default ASP.NET Core MVC conventions.

## Decision

Organize `src/CCIScovery.Web/` using the standard ASP.NET Core MVC layout:

- `Controllers/` (`EventsController`, `AuthController`, `AdminController`, `OrganizationsController`, `ErrorController`)
- `Models/` (domain entities, `Enums/`, and `ViewModels/`)
- `Views/` (`Events/`, `Auth/`, `Admin/`, `Organizations/`, `Shared/`, `_ViewImports.cshtml`, `_ViewStart.cshtml`)
- `Data/` (`AppDbContext` with consolidated `OnModelCreating` configurations, `DatabaseInitializer`, `DemoDataSeeder`, and `Migrations/`)
- `Helpers/` (`EventCapacityCalculator`, `PhilippineTime`, `EnumExtensions`, options, `SecurityHeadersMiddleware`, `HealthResponseWriter`, `LogDirectoryResolver`)

Remove `FeatureViewLocationExpander`, standalone query classes (`ListEventsQuery`, `EventDetailsQuery`), and per-entity configuration files while keeping the exact 5-table SQL Server schema, RBAC policies, security headers, `/health` endpoint, Serilog file logging, and all automated test and analyzer gates intact.

## Consequences

- **Positive:** Immediate familiarity for Visual Studio and ASP.NET Core MVC contributors; zero custom view-location plumbing.
- **Positive:** Simpler onboarding in `docs/mvc-development-guide.md` and `docs/comp019-mapping.md`.
- **Tradeoff:** Feature contracts now live together in `docs/feature-contracts.md` rather than inside per-slice `README.md` files.

## Verification

- `dotnet csharpier check .`, `dotnet build CCIScovery.sln --configuration Release /warnaserror`, `dotnet test CCIScovery.sln --no-build --configuration Release`, and `node scripts/verify-docs.mjs` all pass after the refactor.
