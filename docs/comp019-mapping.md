# COMP 019 Rubric Mapping

COMP 019 (*Applications Development and Emerging Technologies*) requires the final project documentation report to map course concepts directly to the real codebase. Use this table when assembling the submission PDF.

## 1. Software Development Life Cycle (SDLC)

| SDLC phase | Timeline | Repository evidence |
| --- | --- | --- |
| **Planning & Requirements** | Nov 22 – 25 | `docs/team-workflow.md`, `docs/architecture.md`, `docs/feature-contracts.md`, `docs/roadmap.md`, `.github/ISSUE_TEMPLATE/feature_request.yml` |
| **Design** | Nov 22 – 25 | `docs/database-schema.md` (ERD), `docs/decisions/0001..0005` (ADRs), `docs/mvc-development-guide.md` |
| **Implementation** | Nov 26 – Dec 8 | `docs/roadmap.md`, `src/CCIScovery.Web/Models/`, `Data/`, `Helpers/`, `Controllers/`, and `Views/` (2-stage feature-sliced parallel workflow: Backend Track A by Levy, Backend Track B by Charles, Frontend UI by Alex) |
| **Testing & QA** | Continuous (Nov 22 – Dec 12) | `tests/CCIScovery.Tests/`, `docs/qa-test-plan.md`, `.github/workflows/ci.yml` |
| **Deployment & Handover** | Dec 13 – 15 | `docs/runbook.md`, `README.md`, `CHANGELOG.md`, `logs/` |

> [!NOTE]
> Implementation uses a **2-stage feature-sliced parallel workflow** tracked in [`docs/roadmap.md`](roadmap.md): Stage 1 delivers backend controllers, view models, minimal unstyled placeholder views, and xUnit tests across **Track A** (Levy Delos Reyes) and **Track B** (Charles Galano); Stage 2 implements the finalized Razor UI concepts and assets across every workspace (**Frontend Lead**: Alex Berin).

## 2. Model-View-Controller (MVC)

| MVC responsibility | Concrete files in CCIScovery |
| --- | --- |
| **Models** | `src/CCIScovery.Web/Models/` (`ApplicationUser`, `Organization`, `Event`, `Registration`, `Bookmark`), `Models/Enums/`, and `Models/ViewModels/` (`EventViewModels.cs`, `AuthViewModels.cs`, `RegistrationViewModels.cs`, `BookmarkViewModels.cs`, `AttendanceViewModels.cs`, `OrganizationViewModels.cs`, `OrganizerWorkspaceViewModel.cs`, `AdminViewModels.cs`, `AdminDashboardViewModel.cs`, `StudentProfileInputModel.cs`, `PaginationViewModel.cs`, `ErrorViewModel.cs`) |
| **Views** | Razor `.cshtml` files under `src/CCIScovery.Web/Views/` (`Views/Events/`, `Views/Auth/`, `Views/Registrations/`, `Views/Bookmarks/`, `Views/Attendance/`, `Views/Organizations/`, `Views/Admin/`, `Views/Profile/`, `Views/Info/`, `Views/Shared/_Layout.cshtml`) |
| **Controllers** | `src/CCIScovery.Web/Controllers/` (`EventsController`, `AuthController`, `RegistrationsController`, `BookmarksController`, `AttendanceController`, `OrganizationsController`, `AdminController`, `ProfileController`, `LiveController`, `InfoController`, `ErrorController`) |

## 3. SOLID Principles

| Principle | How CCIScovery applies it | Codebase example |
| --- | --- | --- |
| **Single Responsibility (SRP)** | Focused domain rules, persistence context, upload storage, realtime tracking, caching policies, and security middleware each own one concern | `EventCapacityCalculator.cs`, `ScheduleConflictDetector.cs`, `BlobUploadStore.cs`, `LiveUpdateTracker.cs`, `AppDbContext.cs`, `SecurityHeadersMiddleware.cs`, `NoStoreAuthenticatedFilter.cs`, `AnonymousPublicOutputCachePolicy.cs`, `PhilippineTime.cs` |
| **Open/Closed (OCP)** | New features are added via new controllers, view models, and views without modifying shared auth or layout plumbing | `Views/Shared/_Layout.cshtml`, `AppPolicies.cs` |
| **Liskov Substitution (LSP)** | `AppDbContext` cleanly works with both SQL Server (production/local dev) and SQLite (in-process integration tests) through EF Core's relational abstractions; `ApplicationUser` extends `IdentityUser<int>` without breaking Identity contracts | `DatabaseInitializer.cs`, `CCIScoveryWebApplicationFactory.cs`, `ApplicationUser.cs` |
| **Interface Segregation (ISP)** | Small, purpose-built ASP.NET Core interfaces (`IHostedService`, `IHealthCheck`, `IOutputCachePolicy`) rather than bloated multi-method repositories | `DatabaseInitializer.cs`, `CachedDatabaseHealthCheck.cs`, `AnonymousPublicOutputCachePolicy.cs` |
| **Dependency Inversion (DIP)** | Controllers and initializers depend on abstractions (`TimeProvider`, `IOptions<DatabaseOptions>`, `ILogger<T>`, `UserManager<T>`, `IOutputCacheStore`) injected via primary constructors | `EventsController.cs`, `AdminController.cs`, `DatabaseInitializer.cs`, `AuthController.cs` |

## 4. Version Control (Git)

- Branching strategy (`prod` protected release branch, `dev` default integration branch, `feat/<feature>-<name>`, `fix/<issue>-<name>`) documented in [`docs/team-workflow.md`](team-workflow.md), [`docs/git-and-pr-guide.md`](git-and-pr-guide.md), and [`CONTRIBUTING.md`](../CONTRIBUTING.md).
- Standardized pull request records in [`.github/PULL_REQUEST_TEMPLATE.md`](../.github/PULL_REQUEST_TEMPLATE.md) and automated CI checks in [`.github/workflows/ci.yml`](../.github/workflows/ci.yml).

## 5. Quality Assurance & Testing

- **Unit tests**: `tests/CCIScovery.Tests/Unit/` (`BlobUploadStoreTests`, `EventCapacityCalculatorTests`, `LiveUpdateTrackerTests`, `ModelAndHelperTests`, `PhilippineTimeTests`, `ScheduleConflictDetectorTests`).
- **Integration & security tests**: `tests/CCIScovery.Tests/Integration/` (`AdminTests`, `AttendanceTests`, `AuthAndRbacTests`, `BookmarksTests`, `CloudReadinessTests`, `DatabaseConstraintsTests`, `EventDiscoveryTests`, `EventLifecycleIntegrationTests`, `HealthEndpointTests`, `InfoPagesTests`, `LiveUpdatesTests`, `OrganizationRegistrationAndFeedTests`, `OrganizationsTests`, `PosterUploadTests`, `ProfileTests`, `RegistrationsTests`, `SecurityAndRemediationTests`) running against the real ASP.NET Core MVC pipeline and relational SQLite with foreign keys enabled.
- **Static & formatting gates**: `dotnet csharpier check .`, `dotnet build --configuration Release /warnaserror` (`AnalysisLevel=latest-recommended`), and `node scripts/verify-docs.mjs`.
