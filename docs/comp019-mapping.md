# COMP 019 Rubric Mapping

COMP 019 (*Applications Development and Emerging Technologies*) requires the final project documentation report to map course concepts directly to the real codebase. Use this table when assembling the submission PDF.

## 1. Software Development Life Cycle (SDLC)

| SDLC phase | Timeline | Repository evidence |
| --- | --- | --- |
| **Planning & Requirements** | Nov 22 – 25 | `docs/team-workflow.md`, `docs/architecture.md`, `src/CCIScovery.Web/Features/*/README.md`, `.github/ISSUE_TEMPLATE/feature_slice.yml` |
| **Design** | Nov 22 – 25 | `docs/database-schema.md` (ERD), `docs/decisions/0001..0003` (ADRs), `docs/vertical-slicing-guide.md` |
| **Implementation** | Nov 26 – Dec 8 | `src/CCIScovery.Web/Domain/`, `Infrastructure/`, `Features/Auth/`, `Features/Events/`, and team slice folders |
| **Testing & QA** | Continuous (Nov 22 – Dec 12) | `tests/CCIScovery.Tests/`, `docs/qa-test-plan.md`, `.github/workflows/ci.yml` |
| **Deployment & Handover** | Dec 13 – 15 | `docs/runbook.md`, `README.md`, `CHANGELOG.md`, `logs/` |

## 2. Model-View-Controller (MVC) with Vertical Slicing

| MVC responsibility | Concrete files in CCIScovery |
| --- | --- |
| **Models & Domain** | `src/CCIScovery.Web/Domain/Entities/` (`ApplicationUser`, `Organization`, `Event`, `Registration`, `Bookmark`) and slice view models (`EventViewModels.cs`, `AuthViewModels.cs`) |
| **Views** | Razor `.cshtml` files co-located in each slice (`Features/Events/Index.cshtml`, `Features/Events/Details.cshtml`, `Features/Auth/Login.cshtml`, `Features/Auth/Register.cshtml`, `Features/Shared/_Layout.cshtml`), discovered via `FeatureViewLocationExpander` |
| **Controllers** | Thin HTTP entry points (`EventsController`, `AuthController`, `AdminController`, `OrganizationsController`, `ErrorController`) delegating query/domain work to focused handlers |

## 3. SOLID Principles

| Principle | How CCIScovery applies it | Codebase example |
| --- | --- | --- |
| **Single Responsibility (SRP)** | One entity, one EF Core configuration, and one query handler per responsibility | `RegistrationConfiguration.cs`, `ListEventsQuery.cs`, `EventCapacityCalculator.cs`, `SecurityHeadersMiddleware.cs` |
| **Open/Closed (OCP)** | New features are added as new folders under `Features/` and discovered without modifying existing controllers or view-engine plumbing | `FeatureViewLocationExpander.cs` + `Features/<NewSlice>/` |
| **Liskov Substitution (LSP)** | `AppDbContext` cleanly works with both SQL Server (production/local dev) and SQLite (in-process integration tests) through EF Core's relational abstractions; `ApplicationUser` extends `IdentityUser<int>` without breaking Identity contracts | `DatabaseInitializer.cs`, `CCIScoveryWebApplicationFactory.cs`, `ApplicationUser.cs` |
| **Interface Segregation (ISP)** | Small, purpose-built ASP.NET Core interfaces (`IEntityTypeConfiguration<T>`, `IViewLocationExpander`, `IHostedService`) rather than bloated multi-method repositories | `Infrastructure/Data/Configurations/*.cs`, `FeatureViewLocationExpander.cs` |
| **Dependency Inversion (DIP)** | High-level controllers and handlers depend on abstractions (`TimeProvider`, `IOptions<DatabaseOptions>`, `ILogger<T>`, `UserManager<T>`) injected via primary constructors | `ListEventsQuery.cs`, `DatabaseInitializer.cs`, `AuthController.cs` |

## 4. Version Control (Git)

- Branching strategy (`prod` protected release branch, `dev` default integration branch, `feat/<slice>-<name>`, `fix/<issue>-<name>`) documented in [`docs/team-workflow.md`](team-workflow.md), [`docs/git-and-pr-guide.md`](git-and-pr-guide.md), and [`CONTRIBUTING.md`](../CONTRIBUTING.md).
- Standardized pull request records in [`.github/PULL_REQUEST_TEMPLATE.md`](../.github/PULL_REQUEST_TEMPLATE.md) and automated CI checks in [`.github/workflows/ci.yml`](../.github/workflows/ci.yml).

## 5. Quality Assurance & Testing

- **Unit tests**: `tests/CCIScovery.Tests/Unit/` (`EventCapacityCalculatorTests`, `FeatureViewLocationExpanderTests`).
- **Integration & security tests**: `tests/CCIScovery.Tests/Integration/` (`HealthEndpointTests`, `DatabaseConstraintsTests`, `AuthAndRbacTests`, `EventDiscoveryTests`) running against the real ASP.NET Core MVC pipeline and relational SQLite with foreign keys enabled.
- **Static & formatting gates**: `dotnet csharpier check .`, `dotnet build --configuration Release /warnaserror` (`AnalysisLevel=latest-recommended`), and `node scripts/verify-docs.mjs`.
