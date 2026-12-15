# COMP 019 Rubric Mapping

> **At a Glance — COMP 019 Sections I–VII Quick Index**
>
> | Section | COMP 019 Topic | Primary Repository Evidence |
> | --- | --- | --- |
> | **Section I** | Software Development Life Cycle (SDLC) & Requirements | [`roadmap.md`](roadmap.md), [`team-workflow.md`](team-workflow.md), [`architecture.md`](architecture.md), [`feature-contracts.md`](feature-contracts.md) |
> | **Section II** | Model-View-Controller (MVC) Architecture | `src/CCIScovery.Web/Models/`, `Views/`, `Controllers/` (11 `sealed` controllers) |
> | **Section III** | OOP & SOLID Principles | `Helpers/`, `Data/AppDbContext.cs`, `Data/DatabaseInitializer.cs`, `Controllers/` |
> | **Section IV** | Database Design & EF Core Code-First Migrations | [`database-schema.md`](database-schema.md), `Data/AppDbContext.cs`, `Data/Migrations/` (3 migrations) |
> | **Section V** | Version Control (Git), PR Governance & CI/CD | [`git-and-pr-guide.md`](git-and-pr-guide.md), [`CONTRIBUTING.md`](../CONTRIBUTING.md), `.github/workflows/ci.yml`, `deploy-azure.yml` |
> | **Section VI** | Quality Assurance, NUnit 4 AAA Testing & Visual Studio Test Explorer | [`qa-test-plan.md`](qa-test-plan.md), [`tests/CCIScovery.Tests/README.md`](../tests/CCIScovery.Tests/README.md) (**270** NUnit 4 tests: **50** Unit + **220** Integration), [ADR 0006](decisions/0006-nunit-test-framework.md) |
> | **Section VII** | Security Hardening, Cloud Deployment & Operations | [`runbook.md`](runbook.md), [`azure-deployment.md`](azure-deployment.md), `Program.cs`, `Helpers/BlobUploadStore.cs`, `SecurityHeadersMiddleware.cs` |

---

COMP 019 (*Applications Development and Emerging Technologies*) requires the final project documentation report (`DOC-X1`, `DOC-X2`) to map course concepts directly to the live codebase. Use Sections I–VII below when assembling and verifying the submission PDF.

## Section I: Software Development Life Cycle (SDLC)

| SDLC Phase | Timeline | Team / Role Focus | Repository Evidence |
| --- | --- | --- | --- |
| **Planning & Requirements** | Nov 22 – 25 | Scope, role roster, feature contracts, issue templates | [`docs/team-workflow.md`](team-workflow.md), [`docs/architecture.md`](architecture.md), [`docs/feature-contracts.md`](feature-contracts.md), [`docs/roadmap.md`](roadmap.md), [`.github/ISSUE_TEMPLATE/feature_request.yml`](../.github/ISSUE_TEMPLATE/feature_request.yml) |
| **Design** | Nov 22 – 25 | 5-table ERD, ADRs (`0001`–`0006`), MVC conventions | [`docs/database-schema.md`](database-schema.md), [`docs/decisions/README.md`](decisions/README.md), [`docs/mvc-development-guide.md`](mvc-development-guide.md), [`docs/frontend-ui-guide.md`](frontend-ui-guide.md) |
| **Implementation** | Nov 26 – Dec 8 | 2-stage parallel feature-sliced build (Track A: Levy Delos Reyes; Track B: Charles Galano; Frontend & Coordinator: Alex Berin) | [`docs/roadmap.md`](roadmap.md), `src/CCIScovery.Web/Models/`, `Data/`, `Helpers/`, `Controllers/`, `Views/`, `wwwroot/` |
| **Testing & QA** | Nov 22 – Dec 12 | 270 automated NUnit 4 tests + manual Criteria for Finals & usability (`QA-CH1`, `QA-CH2` by Charlotte Almieda) | [`tests/CCIScovery.Tests/README.md`](../tests/CCIScovery.Tests/README.md), [`docs/qa-test-plan.md`](qa-test-plan.md), [`.github/workflows/ci.yml`](../.github/workflows/ci.yml) |
| **Documentation, Deployment & Handover** | Dec 1 – Dec 15 | COMP 019 final report & PDF (`DOC-X1`, `DOC-X2` by Xander Rodriguez), Azure cutover, LocalDB offline fallback | [`docs/runbook.md`](runbook.md), [`docs/azure-deployment.md`](azure-deployment.md), [`README.md`](../README.md), [`CHANGELOG.md`](../CHANGELOG.md), [`logs/README.md`](../logs/README.md) |

---

## Section II: Model-View-Controller (MVC) Architecture

CCIScovery follows standard ASP.NET Core MVC folder conventions ([ADR 0004](decisions/0004-standard-mvc-folder-structure.md)) with zero SPA frameworks or over-abstracted service/repository layers:

| MVC Layer | Responsibility | Concrete Files (`src/CCIScovery.Web/`) |
| --- | --- | --- |
| **Models — Entities** | Domain entities persisted by EF Core | `Models/ApplicationUser.cs`, `Organization.cs`, `Event.cs`, `Registration.cs`, `Bookmark.cs` |
| **Models — Enums** | Role names, policy constants, and domain statuses | `Models/Enums/AppRoles.cs`, `AppPolicies.cs`, `OrganizationStatus.cs`, `EventCategory.cs`, `EventType.cs`, `EventStatus.cs`, `RegistrationStatus.cs`, `AttendanceStatus.cs` |
| **Models — ViewModels** | `sealed` ViewModels and DataAnnotations InputModels | `Models/ViewModels/EventViewModels.cs`, `AuthViewModels.cs`, `RegistrationViewModels.cs`, `BookmarkViewModels.cs`, `AttendanceViewModels.cs`, `OrganizationViewModels.cs`, `OrganizerWorkspaceViewModel.cs`, `AdminViewModels.cs`, `AdminDashboardViewModel.cs`, `StudentProfileInputModel.cs`, `PaginationViewModel.cs`, `ErrorViewModel.cs` |
| **Views (Razor `.cshtml`)** | Server-rendered semantic HTML + Bootstrap 5 + custom CSS + TagHelpers (`asp-action`, `asp-for`, antiforgery) | `Views/Events/`, `Views/Auth/`, `Views/Registrations/`, `Views/Bookmarks/`, `Views/Attendance/`, `Views/Organizations/`, `Views/Admin/`, `Views/Profile/`, `Views/Info/`, `Views/Shared/` (`_Layout.cshtml`, `_AppNavigation.cshtml`, `_AdminNavigation.cshtml`, `_PublicHeader.cshtml`, `_FlashToasts.cshtml`, `_Pagination.cshtml`, `_EventPoster.cshtml`, `_ProfileImage.cshtml`, `Error.cshtml`, `RateLimited.cshtml`) |
| **Controllers (`sealed`)** | Thin HTTP request handling, policy checks (`[Authorize]`), direct `AppDbContext` EF Core queries, `[ValidateAntiForgeryToken]` | `Controllers/EventsController.cs`, `AuthController.cs`, `RegistrationsController.cs`, `BookmarksController.cs`, `AttendanceController.cs`, `OrganizationsController.cs`, `AdminController.cs`, `ProfileController.cs`, `LiveController.cs`, `InfoController.cs`, `ErrorController.cs` |

---

## Section III: OOP & SOLID Principles

| Principle | How CCIScovery Applies It | Concrete Codebase Examples (`src/CCIScovery.Web/`) |
| --- | --- | --- |
| **Single Responsibility (SRP)** | Pure domain calculations, storage, realtime versioning, caching policies, security headers, and EF persistence each own one well-defined responsibility | `Helpers/EventCapacityCalculator.cs`, `Helpers/ScheduleConflictDetector.cs`, `Helpers/PhilippineTime.cs`, `Helpers/BlobUploadStore.cs`, `Helpers/PosterStorage.cs`, `Helpers/ProfileImages.cs`, `Helpers/LiveUpdateTracker.cs`, `Helpers/SecurityHeadersMiddleware.cs`, `Helpers/NoStoreAuthenticatedFilter.cs`, `Helpers/AnonymousPublicOutputCachePolicy.cs`, `Data/AppDbContext.cs` |
| **Open/Closed (OCP)** | New features, output cache rules, and authorization policies extend via new controllers, policies, and views without rewriting shared layout or auth plumbing | `Models/Enums/AppPolicies.cs`, `Views/Shared/_Layout.cshtml`, `Program.cs` (named rate-limiting and output-cache policies) |
| **Liskov Substitution (LSP)** | `AppDbContext` operates identically across SQL Server (Azure SQL / LocalDB) and relational SQLite (`Testing`) through EF Core relational abstractions; `ApplicationUser` extends `IdentityUser<int>` without breaking Identity contracts | `Data/AppDbContext.cs`, `Data/DatabaseInitializer.cs`, `Models/ApplicationUser.cs`, `tests/CCIScovery.Tests/Infrastructure/CCIScoveryWebApplicationFactory.cs` |
| **Interface Segregation (ISP)** | Small, purpose-built ASP.NET Core interfaces (`IHostedService`, `IHealthCheck`, `IOutputCachePolicy`, `IAsyncActionFilter`) instead of bloated multi-method repositories | `Data/DatabaseInitializer.cs` (`IHostedService`), `Helpers/CachedDatabaseHealthCheck.cs` (`IHealthCheck`), `Helpers/AnonymousPublicOutputCachePolicy.cs` (`IOutputCachePolicy`), `Helpers/NoStoreAuthenticatedFilter.cs` (`IAsyncActionFilter`) |
| **Dependency Inversion (DIP)** | Controllers and initializers depend on injected abstractions (`TimeProvider`, `IOptions<DatabaseOptions>`, `ILogger<T>`, `UserManager<ApplicationUser>`, `IOutputCacheStore`, `IMemoryCache`) via primary constructors | `Controllers/EventsController.cs`, `Controllers/AdminController.cs`, `Controllers/AuthController.cs`, `Data/DatabaseInitializer.cs` |

---

## Section IV: Database Design & EF Core Code-First Migrations

- **Provider & Context:** EF Core 10 Code-First via `AppDbContext : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>` (`src/CCIScovery.Web/Data/AppDbContext.cs`), targeting **Azure SQL Database** (cloud), **SQL Server LocalDB** (local dev/offline fallback), and relational **SQLite** with `PRAGMA foreign_keys = ON;` (tests).
- **Locked 5-Table Baseline:** `AspNetUsers` (+ Identity tables), `Organizations`, `Events`, `Registrations`, `Bookmarks` ([`docs/database-schema.md`](database-schema.md)).
- **SQL-Layer Integrity:** Unique indexes on `Organizations(ShortCode)`, `Registrations(UserId, EventId)`, `Registrations(CheckInToken)`, and `Bookmarks(UserId, EventId)`, plus composite discovery/count indexes (`Events(Status, StartDateUtc)`, `Events(Status, EndDateUtc, StartDateUtc)`, `Registrations(EventId, Status)`) and explicit `SetNull`/`Restrict`/`Cascade` delete rules.
- **EF Core Migrations (`src/CCIScovery.Web/Data/Migrations/`):**
  1. `20261127082544_InitialCreate.cs` — baseline schema, unique indexes, and foreign-key delete behaviors.
  2. `20261205083944_AddDiscoveryAndRegistrationCompositeIndexes.cs` — composite discovery and registration count indexes.
  3. `20261212024007_AddEventPosterPath.cs` — nullable `Events.PosterPath` (`nvarchar(300)`).
- **Idempotent Seeding (`src/CCIScovery.Web/Data/DemoDataSeeder.cs` & `DatabaseInitializer.cs`):** Always ensures RBAC roles; seeds demo accounts/events only in `Development`/`Testing`; supports production bootstrap via `Database__SeedOrganizations`, `Database__BootstrapAdminEmail`, `Database__BootstrapAdminPassword`, and optional `Database__SeedSampleEvents`.

---

## Section V: Version Control (Git), PR Governance & CI/CD

- **Branching Strategy:** `prod` (protected release branch), `dev` (default integration branch), historical feature branches (`feat/be-*`, `feat/fe-*` — now frozen/archived), and active post-implementation branches from `dev` (`polish/<short-name>`, `fix/<short-name>`, `docs/<short-name>`, `qa/<short-name>`). Documented in [`docs/git-and-pr-guide.md`](git-and-pr-guide.md), [`docs/team-workflow.md`](team-workflow.md), and [`CONTRIBUTING.md`](../CONTRIBUTING.md).
- **PR & Issue Governance:** Standardized pull request template ([`.github/PULL_REQUEST_TEMPLATE.md`](../.github/PULL_REQUEST_TEMPLATE.md)), code ownership ([`.github/CODEOWNERS`](../.github/CODEOWNERS)), and issue templates ([`.github/ISSUE_TEMPLATE/`](../.github/ISSUE_TEMPLATE/config.yml)).
- **Automated CI/CD:** [`.github/workflows/ci.yml`](../.github/workflows/ci.yml) enforces CSharpier formatting, Release build `/warnaserror`, NuGet vulnerability scan, `verify-docs.mjs`, and all 270 NUnit 4 tests; [`.github/workflows/deploy-azure.yml`](../.github/workflows/deploy-azure.yml) deploys to Azure App Service (OIDC-first with Publish Profile fallback) and runs post-deploy HTTP/security smoke checks.

---

## Section VI: Quality Assurance, NUnit 4 AAA Testing & Visual Studio Test Explorer

- **Framework & Visual Studio Integration ([ADR 0006](decisions/0006-nunit-test-framework.md)):** NUnit 4 (`NUnit`, `NUnit3TestAdapter`, `NUnit.Analyzers` in `tests/CCIScovery.Tests/CCIScovery.Tests.csproj`), using the **Arrange-Act-Assert (AAA)** pattern and directly discoverable/executable in **Visual Studio Test Explorer** as well as via `dotnet test`.
- **NUnit 4 Patterns Used Across the 270 Tests:**
  - `[assembly: Parallelizable(ParallelScope.Fixtures)]` in [`tests/CCIScovery.Tests/TestAssembly.cs`](../tests/CCIScovery.Tests/TestAssembly.cs) for parallel fixture execution.
  - `[TestFixture]`, `[Test]`, `[TestCase]`, `[TestCaseSource]` (e.g., `ModelAndHelperTests.cs`, `PosterUploadTests.cs`), and `[OneTimeSetUp]` / `[OneTimeTearDown]` + `IDisposable` for shared `WebApplicationFactory` hosts.
- **Unit Tests (`tests/CCIScovery.Tests/Unit/`, `50` tests across `6` files):**
  `BlobUploadStoreTests.cs`, `EventCapacityCalculatorTests.cs`, `LiveUpdateTrackerTests.cs`, `ModelAndHelperTests.cs`, `PhilippineTimeTests.cs`, `ScheduleConflictDetectorTests.cs`.
- **Integration & Security Tests (`tests/CCIScovery.Tests/Integration/`, `220` tests across `17` files):**
  `AdminTests.cs`, `AttendanceTests.cs`, `AuthAndRbacTests.cs`, `BookmarksTests.cs`, `CloudReadinessTests.cs`, `DatabaseConstraintsTests.cs`, `EventDiscoveryTests.cs`, `EventLifecycleIntegrationTests.cs`, `HealthEndpointTests.cs`, `InfoPagesTests.cs`, `LiveUpdatesTests.cs`, `OrganizationRegistrationAndFeedTests.cs`, `OrganizationsTests.cs`, `PosterUploadTests.cs`, `ProfileTests.cs`, `RegistrationsTests.cs`, `SecurityAndRemediationTests.cs` running via `CCIScoveryWebApplicationFactory.cs` against the real ASP.NET Core MVC pipeline and relational SQLite with foreign keys enabled.
- **Manual QA & Usability (`docs/qa-test-plan.md`):** Criteria for Finals verification (`QA-CH1`) and 5+ student usability test protocol (`QA-CH2`) led by Charlotte Almieda.

---

## Section VII: Security Hardening, Cloud Deployment & Operations

- **Security Baseline:** ASP.NET Core Identity (8+ char mixed complexity, 5-attempt lockout, `SecurityStamp` validation + `RoleRevocationTracker`), role policies (`RequireStudent`, `RequireOrganization`, `RequireAdministrator`), `[ValidateAntiForgeryToken]` on all `POST` forms, `Url.IsLocalUrl` open-redirect protection, HTTPS-only `VenueMapUrl` checks, sliding/fixed/concurrency rate limiting (`Program.cs`), security headers (`Helpers/SecurityHeadersMiddleware.cs`), and magic-byte + size validation for uploads (`Helpers/PosterStorage.cs`, `Helpers/ProfileImages.cs`).
- **Cloud Hosting & Offline Fallback:** Azure App Service (`F1` Free) + Azure SQL Database (Free offer) + Azure Blob Storage (`Standard` / `LRS` / `Hot` free tier via `Helpers/BlobUploadStore.cs` with 48 MB cache), with automatic LocalDB + local disk fallback ([`docs/azure-deployment.md`](azure-deployment.md), [`docs/runbook.md`](runbook.md)).
- **Observability & Health:** Serilog structured console + 14-day rolling file logging (`logs/`, `[LoggerMessage]` source-generated methods with zero PII), plus `/health` (`Helpers/CachedDatabaseHealthCheck.cs` & `HealthResponseWriter.cs`).
