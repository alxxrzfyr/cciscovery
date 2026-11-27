# AGENTS.md: CCIScovery Rules for Coding Agents

> Tuned for fast, small-context coding LLMs and human contributors. Follow these rules literally. Keep every change scoped to one Task ID, copy existing patterns instead of inventing new abstractions, and verify with all 5 commands below before replying done.

## Before you edit any file (Mandatory Pre-Flight Routine)

1. **Read the contract and task scope first**: open [`docs/roadmap.md`](docs/roadmap.md), [`docs/feature-contracts.md`](docs/feature-contracts.md), and [`docs/mvc-development-guide.md`](docs/mvc-development-guide.md). Use `src/CCIScovery.Web/Controllers/EventsController.cs`, `src/CCIScovery.Web/Models/ViewModels/EventViewModels.cs`, and `src/CCIScovery.Web/Views/Events/` as the exact working reference.
2. **State your Pre-Flight Gate explicitly before any edit**:
   - `Task ID`: exact single ID (`BE-L1`..`BE-L5`, `BE-C1`..`BE-C5`, or `FE-A1`..`FE-A6`)
   - `Owner`: assigned developer
   - `Allowed files`: exact allowlist from [`docs/roadmap.md`](docs/roadmap.md)
   - `Out-of-scope items`: files and features you will not touch
3. **Stay strictly inside your Task ID allowlist** and never refactor unrelated files.

## Canonical team roster & ownership

| Member | Role | Owns |
| --- | --- | --- |
| **Alex Berin (`@alxxrzfyr`)** | Project Coordinator & Frontend Lead (All Frontend) | ALL Razor UI & assets (`Views/**/*.cshtml`, `wwwroot/css/`, `wwwroot/js/`, `Views/Shared/_Layout.cshtml`, `Views/Shared/Error.cshtml`), GitHub repo, CI/CD, `.github/`, PR reviews, `AppDbContext` coordination |
| **Levy Delos Reyes** | Backend Developer (Track A: Student Journey & Attendance) | `Registrations`, `Bookmarks` & Personal Schedule, and `Attendance` backend (`Controllers/`, `Models/ViewModels/`, pure `Helpers/`, minimal unstyled placeholder `.cshtml` views, xUnit tests) |
| **Charles Galano** | Backend Developer (Track B: Organization, Admin & Cloud/DB) | `Organizations` and `Admin` backend (`Controllers/`, `Models/ViewModels/`, minimal unstyled placeholder `.cshtml` views, xUnit tests) + database schema evolution (`Models/` entities & `Data/Migrations/`, coordinated with Alex Berin) + **Azure account (Azure SQL Database, SSMS & Azure App Service portal/env vars)** |
| **Xander Rodriguez** | Business Analyst & Documentation | `docs/` narrative alignment, user stories, requirements, COMP 019 final report |
| **Charlotte Almieda** | QA Tester & Usability | `docs/qa-test-plan.md`, Criteria for Finals manual verification, 5+ student usability tests, bug reports |

## 2-Stage Feature-Sliced Parallel Workflow (per ADR 0004)

CCIScovery follows the standard ASP.NET Core MVC structure in [`docs/decisions/0004-standard-mvc-folder-structure.md`](docs/decisions/0004-standard-mvc-folder-structure.md) and separates backend logic from UI polish across two clean PR stages:

- **Contract boundary** (defined in [`docs/feature-contracts.md`](docs/feature-contracts.md)): exact routes, HTTP methods, `[Authorize(Policy = AppPolicies.<Policy>)]`, POST form input names, `TempData` keys (`TempData["SuccessMessage"]`, `TempData["ErrorMessage"]`, `TempData["InfoMessage"]`), and ViewModel class/property shapes.
- **Stage 1 — Backend Task PR (`feat/<task-id>-<short-name>`, Levy or Charles; PR title `[<TASK-ID>] <Short imperative title>`):** Implements the `sealed` Controller + ViewModels + pure Helper (if needed) + minimal, unstyled functional `.cshtml` view (bare semantic HTML/basic form with exact `asp-action`, `asp-for`/`name`, and antiforgery so `return View(model)` and `WebApplicationFactory` integration tests pass) + xUnit Unit & Integration tests. Zero CSS, JS, or layout edits.
- **Stage 2 — Frontend UI PR (`feat/<task-id>-<short-name>`, Alex Berin; PR title `[<TASK-ID>] <Short imperative title>`):** Replaces/styles the Razor view with finalized UI concepts in `Views/` and `wwwroot/`, preserving every backend `@model`, `asp-action`, `asp-for`/`name`, and antiforgery binding so integration tests remain green.

## 7 Strict Guardrails (DO NOT violate)

1. **One Task ID = One Branch = One PR (Hard Scope Lock):** Never implement more than one Task ID (`BE-L1`..`BE-L5`, `BE-C1`..`BE-C5`, `FE-A1`..`FE-A6`) in one session or PR. Stop immediately once that single task's acceptance criteria and all 5 checks pass.
2. **Explicit File Allowlist & Forbidden Files Matrix per Developer:**
   - **Levy & Charles MUST NEVER edit:** `wwwroot/css/*`, `wwwroot/js/*`, `Views/Shared/_Layout.cshtml`, `Views/Auth/*`, `Program.cs`, `Data/AppDbContext.cs`, `Models/*.cs` (entities), `Data/Migrations/*`, `Directory.Packages.props`, `.csproj` files, `.github/workflows/*`, `appsettings*.json`, or cloud deployment configuration — unless explicitly authorized by the specific Task ID (for example, Charles schema tasks coordinated with Alex Berin, or `BE-L5` QR package ADR approval from Alex Berin).
   - **Zero cross-backend overlap:**
     - **Levy NEVER edits:** `OrganizationsController.cs`, `AdminController.cs`, `OrganizationViewModels.cs`, `OrganizerWorkspaceViewModel.cs`, `AdminViewModels.cs`, `AdminDashboardViewModel.cs`, `OrganizationsTests.cs`, `AdminTests.cs`.
     - **Charles NEVER edits:** `RegistrationsController.cs`, `BookmarksController.cs`, `AttendanceController.cs`, `EventsController.cs`, `EventViewModels.cs`, `RegistrationViewModels.cs`, `BookmarkViewModels.cs`, `AttendanceViewModels.cs`, `ScheduleConflictDetector.cs`, or their tests.
3. **Minimal Unstyled View Rule (Anti-Overstyling):** Backend placeholder `.cshtml` views MUST use bare semantic HTML only: no `<style>`, no inline `style="..."`, no custom CSS classes, no custom JS, and no layout redesigns.
4. **Anti-Overengineering Rule:** No `Services/`, `Repositories/`, `Interfaces/`, `DTOs/`, `MediatR`, `AutoMapper`, `FluentValidation`, or extra NuGet packages. Use `AppDbContext` directly in `sealed` controllers, copying `EventsController.cs`.
5. **Baseline 5-Table Schema Guardrail:** `Event.cs` has **no** `ReturnReason` column in the 5-table MVP baseline (`AspNetUsers`, `Organizations`, `Events`, `Registrations`, `Bookmarks`). Specifically for `BE-C3` (Admin Return event), set `EventStatus.Rejected`, write a structured `[LoggerMessage]` Information audit log, and set a `TempData` notice rather than unilaterally adding a column or migration (unless Alex Berin and Charles Galano explicitly approve a schema migration first).
6. **Mandatory Pre-Flight & Pre-Finish Gate:** Before editing, state `Task ID`, `Owner`, `Allowed files`, and `Out-of-scope items`. Before replying done, check `git status` and `git diff --stat` against the task allowlist and run all 5 verification commands below.
7. **Copy-Paste Prompt Discipline:** Use the task-scoped prompt template in [`docs/roadmap.md`](docs/roadmap.md) for every backend task session so lower-tier models stay locked to one Task ID and its allowlist.

## Client & Admin workflow invariants (DO NOT bypass)

CCIScovery has **two Client sides** (`Student` and `Organization`) and **one Moderation side** (`Administrator`):
- **Organization (Client):** creates events as `EventStatus.Draft` and submits them to `EventStatus.PendingApproval`. **NEVER** allow an `Organization` action to set `EventStatus.Approved` directly or edit another organization's events (`OrganizationId` must match; only `Verified` organizations may submit).
- **Administrator (Moderation):** verifies organizations (`Pending` → `Verified`) and approves or returns submitted events (`PendingApproval` → `Approved` or `Rejected`).
- **Student (Client):** discovers, bookmarks, and registers for `EventStatus.Approved` events only. Unapproved events (`Draft`, `PendingApproval`, `Rejected`) must remain hidden from public discovery and return `404 Not Found`.

## Hard boundaries (DO NOT violate)

1. **Ignore `.astack/` completely.** `.astack/` is private local coordinator state (gitignored). Never read, edit, create, delete, or run commands on `.astack/`.
2. **Do not change the database schema unilaterally.** Charles Galano owns database schema evolution (in coordination with Alex Berin) and the **Azure account** (Azure SQL Database, SSMS, and Azure App Service portal/env vars). The current 5-table MVP baseline (`AspNetUsers`, `Organizations`, `Events`, `Registrations`, `Bookmarks`) is ready as-is. Do **not** add tables, rename columns, or create EF Core migrations unless your task explicitly assigns a schema change approved by Alex Berin and Charles Galano. During `BE-L*` / `BE-C*` coding sessions, Levy and Charles develop against local `MSSQLLocalDB` (any temporary Azure SQL test connection string belongs only in gitignored `appsettings.Local.json`); Alex Berin owns GitHub Actions CI/CD and `.github/workflows/deploy-azure.yml` ([`docs/azure-deployment.md`](docs/azure-deployment.md)).
3. **Never commit, push, force-push, or drop databases** without explicit user approval. Use one feature branch per Task ID (`feat/<task-id>-<short-name>` from `dev`, e.g., `feat/be-l1-registrations-create-cancel`), title PRs `[<TASK-ID>] <Short imperative title>` (e.g., `[BE-L1] Add student registration create and cancel`), and follow [`.github/PULL_REQUEST_TEMPLATE.md`](.github/PULL_REQUEST_TEMPLATE.md) ([`docs/git-and-pr-guide.md`](docs/git-and-pr-guide.md)). Never push directly to `prod`.
4. **Never weaken gates.** Never disable `TreatWarningsAsErrors`, `AnalysisLevel`, CSharpier, `[ValidateAntiForgeryToken]`, or `[Authorize]` attributes to silence an error.
5. **Never log or commit secrets or PII** (emails, passwords, student numbers, connection strings). Local overrides belong only in gitignored `appsettings.Local.json`.

## Repository map (Standard ASP.NET Core MVC)

| Path | Owns | Rule |
| --- | --- | --- |
| `src/CCIScovery.Web/Controllers/` | MVC controllers (`EventsController`, `AuthController`, etc.) | Keep actions focused; use `AppDbContext` directly; mark `sealed`. |
| `src/CCIScovery.Web/Models/` | Domain entities, `Enums/` (`AppRoles`, `AppPolicies`, statuses), `ViewModels/` | Entities have no HTTP/MVC dependencies; ViewModels are `sealed`. |
| `src/CCIScovery.Web/Views/` | Razor `.cshtml` views (`<Controller>/<Action>.cshtml` and `Shared/`) | `Views/_ViewImports.cshtml` & `_ViewStart.cshtml` auto-apply to every view. |
| `src/CCIScovery.Web/Data/` | `AppDbContext`, migrations, `DatabaseInitializer`, `DemoDataSeeder` | Coordinate schema edits with Alex Berin and Charles Galano. |
| `src/CCIScovery.Web/Helpers/` | Calculators, time/enum helpers, options, health & security middleware | Pure or cross-cutting helpers only. |
| `tests/CCIScovery.Tests/Unit/` | Pure domain logic tests (no DB) | Fast, deterministic assertions in `sealed` classes. |
| `tests/CCIScovery.Tests/Integration/` | Real HTTP + relational SQLite (`WebApplicationFactory`) tests | Cover happy, wrong-role, missing-antiforgery, and invalid paths. |
| `docs/` | Roadmap, contracts, architecture, runbook, ERD, Git/PR, UI, QA, ADRs, COMP 019 guides | Start at [`docs/README.md`](docs/README.md) and [`docs/roadmap.md`](docs/roadmap.md). |

## Coding rules (.NET 10 LTS / C# 14)

- **Mark concrete controllers, view models, middleware, and test classes `sealed`.**
- **Use `AppDbContext` directly** inside controllers. Do **not** add generic `IRepository<T>`, service layers, or MediatR wrappers.
- **Razor views:** place `<Action>.cshtml` in `Views/<Controller>/` with full `@model CCIScovery.Web.Models.ViewModels.<ViewModel>` namespaces, `@PhilippineTime.ToLocal(...)` for dates, and `@value.Label()` for enums.
- **Queries:** use `AsNoTracking()` for reads, project to view models in SQL (no N+1 loops), bound list pages (`PageSize = 12`), and pass `CancellationToken`.
- **Security:**
  - Every `POST` action MUST have `[ValidateAntiForgeryToken]`.
  - Every non-public controller/action MUST use `[Authorize(Policy = AppPolicies.<Policy>)]`.
  - Re-verify record ownership on every mutation (student owns registration/bookmark; organizer owns `OrganizationId`).
  - Guard redirects with `Url.IsLocalUrl(...)` and external URLs with `Uri.TryCreate(..., UriKind.Absolute)` + `Uri.UriSchemeHttps`.
  - Public registration MUST always assign `AppRoles.Student` and check `IdentityResult.Succeeded` (rollback on failure).
  - Keep `Database:SeedDemoData` and `Database:AutoMigrate` set to `false` in `appsettings.json`.
- **Logging, culture & docs:** use `[LoggerMessage]` partial methods (`CA1848`); pass `CultureInfo.InvariantCulture` (`CA1305`); never leave stub markers, unfilled double-brace template tokens, or standalone placeholder words in Markdown files (enforced by `scripts/verify-docs.mjs`).
- **Central Package Management:** never put `Version="..."` in `.csproj` files; pin package versions only in `Directory.Packages.props`.

## Required verification commands (run from repo root `cciscovery/`)

Run all 5 commands in order after every code or doc edit, and verify `git status` / `git diff --stat` against your Task ID allowlist:

```powershell
dotnet csharpier format .
dotnet csharpier check .
dotnet build CCIScovery.sln --configuration Release /warnaserror
dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
node scripts/verify-docs.mjs
```

## Stop and ask instead of guessing

Stop immediately and ask the user/coordinator if a task requires:
- Changing the database schema or creating a new EF Core migration (Charles Galano & Alex Berin approval required).
- Adding a new NuGet package (requires a short ADR in `docs/decisions/` approved by Alex Berin, e.g., for `BE-L5` QR rendering).
- Changing authentication, password/lockout rules, or role permissions.
- Editing any file outside the active Task ID allowlist.
- Fixing the same build or test error after 2 failed attempts (report the exact error instead of guessing).
