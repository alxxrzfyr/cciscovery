# MVC Development Guide

> **At a Glance:** CCIScovery uses standard **ASP.NET Core MVC (`.NET 10 LTS / C# 14`)** under `src/CCIScovery.Web/` with `AppDbContext` used directly in `sealed` controllers (no repositories, services, or MediatR). All core feature slices are **live on `dev`**. New backend/frontend changes use `polish/*` or `fix/*` branches off `dev`, preserve existing contracts in [`feature-contracts.md`](feature-contracts.md), and are verified by **270 NUnit 4 tests** (`50` Unit + `220` Integration).

| Folder (`src/CCIScovery.Web/`) | Owns | Key Rule |
| --- | --- | --- |
| `Controllers/` | Routing, authorization, queries, commands (`EventsController`, `AuthController`, `RegistrationsController`, `BookmarksController`, `AttendanceController`, `OrganizationsController`, `AdminController`, `ProfileController`, `LiveController`, `InfoController`, `ErrorController`) | Mark `sealed`; use `AppDbContext` directly; pass `CancellationToken` |
| `Models/` | EF Core domain entities (`ApplicationUser`, `Organization`, `Event`, `Registration`, `Bookmark`), `Enums/`, and `ViewModels/` | Entities have zero HTTP/MVC dependencies; ViewModels are `sealed` |
| `Views/` | Razor `.cshtml` views (`Views/<Controller>/<Action>.cshtml`) and `Views/Shared/` | Preserve `@model`, `asp-action`, `asp-for`/`name`, `TempData` keys, and antiforgery |
| `Data/` | `AppDbContext`, `Migrations/`, `DatabaseInitializer`, `DemoDataSeeder` | 5-table schema locked; coordinate edits with Alex Berin & Charles Galano |
| `Helpers/` | `EventCapacityCalculator`, `ScheduleConflictDetector`, `PhilippineTime`, `EnumExtensions`, `BlobUploadStore`, `PosterStorage`, `ProfileImages`, `LiveUpdateTracker`, options, middleware, health/logging helpers | Pure domain logic or cross-cutting helpers only |

---

## Reference Pattern: `EventsController`

Study `src/CCIScovery.Web/Controllers/EventsController.cs`, `src/CCIScovery.Web/Models/ViewModels/EventViewModels.cs`, and `src/CCIScovery.Web/Views/Events/` before changing or extending any MVC feature:

- `EventsController.cs`: Thin `sealed` MVC controller using `AppDbContext` (`AsNoTracking()` for reads), SQL projections (no N+1 loops), bounded pagination (`PageSize = 12`), and `TimeProvider`.
- `Helpers/EventCapacityCalculator.cs`: Pure static domain logic that is cheap to unit test without a database.
- `Models/ViewModels/EventViewModels.cs`: Immutable `sealed` view models and search criteria (using C# 14 `field` normalization where appropriate).
- `Views/Events/Index.cshtml` and `Details.cshtml`: Strongly-typed Razor views resolved automatically by ASP.NET Core MVC.

---

## Making a Polish or Bug Fix Change (Current Phase)

1. **Read context & state Pre-Flight Gate:** Check [`../AGENTS.md`](../AGENTS.md), [`roadmap.md`](roadmap.md), and [`feature-contracts.md`](feature-contracts.md) for your target area.
2. **Branch fresh from `dev`:** Run `git checkout -b polish/<short-name>` or `git checkout -b fix/<short-name>`. Never checkout or reuse archived `feat/be-*` or `feat/fe-*` branches.
3. **Keep architecture lean (Anti-Overengineering Rule):**
   - Use `AppDbContext` directly inside `sealed` controllers. Never add `Services/`, `Repositories/`, `Interfaces/`, `DTOs/`, `MediatR`, `AutoMapper`, `FluentValidation`, or unapproved NuGet packages.
   - Do not add columns, tables, or EF Core migrations without explicit approval from Charles Galano and Alex Berin.
4. **Enforce security, logging & culture rules:**
   - Apply `[Authorize(Policy = AppPolicies.<Policy>)]` on every non-public controller or action.
   - Apply `[ValidateAntiForgeryToken]` on every `POST` action.
   - Re-verify record ownership on every mutation (for example, a student cancels only their own registration; an organizer edits only their own `OrganizationId`'s events).
   - Guard redirects with `Url.IsLocalUrl(...)` and external URLs with `Uri.TryCreate(..., UriKind.Absolute)` + `Uri.UriSchemeHttps`.
   - Use `[LoggerMessage]` partial methods (`CA1848`), pass `CultureInfo.InvariantCulture` (`CA1305`), and never log emails, passwords, student numbers, or secrets.
5. **Preserve live contracts & standard `TempData` keys:**
   - Keep `@model`, `asp-action`, `asp-for`/`name`, and antiforgery bindings intact when editing views or controller actions.
   - Always use `TempData["SuccessMessage"]`, `TempData["ErrorMessage"]`, and `TempData["InfoMessage"]` so `_FlashToasts.cshtml` renders notifications uniformly.
6. **Update or add NUnit 4 tests:**
   - Pure domain rules go in `tests/CCIScovery.Tests/Unit/` using explicit Arrange-Act-Assert blocks.
   - End-to-end HTTP + relational SQLite (`WebApplicationFactory`) behavior (happy path, wrong role, missing antiforgery token, duplicate/invalid input) goes in `tests/CCIScovery.Tests/Integration/`.
7. **Format and verify all 5 gates before opening a PR:**
   ```powershell
   dotnet csharpier format .
   dotnet csharpier check .
   dotnet build CCIScovery.sln --configuration Release /warnaserror
   dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
   node scripts/verify-docs.mjs
   ```

---

## Historical Context: 2-Stage Delivery Model (Completed in `dev`)

> [!NOTE]
> Core feature tasks (`BE-L1..L5`, `BE-C1..C5`, `FE-A1..A6`) are **complete and merged into `dev`**. This section documents the historical delivery split that shaped the codebase; do **not** revert styled Razor views to unstyled HTML or open new `feat/*` branches.

- **Stage 1 — Backend Tracks A & B (Levy Delos Reyes & Charles Galano):** Delivered `sealed` controllers, ViewModels, pure helpers, minimal semantic HTML Razor views (locking `@model`, routes, form inputs, `TempData` keys, and antiforgery), and NUnit integration tests. Track A (`Registrations`, `Bookmarks`, `Attendance`) and Track B (`Organizations`, `Admin`, schema evolution coordinated with Alex Berin) stayed strictly isolated.
- **Stage 2 — Frontend UI (Alex Berin):** Styled and replaced the minimal Stage 1 placeholders under `FE-A1..A6` using modular CSS (`wwwroot/css/`), vanilla JS (`wwwroot/js/`), and shared partials (`Views/Shared/`) while keeping every backend contract and integration test green.
