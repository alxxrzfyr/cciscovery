# MVC Development Guide

CCIScovery uses a standard **ASP.NET Core MVC** folder layout under `src/CCIScovery.Web/`:

- `Models/` — EF Core domain entities, `Enums/`, and `ViewModels/`
- `Controllers/` — MVC controllers handling routing, authorization, queries, and commands
- `Views/` — Razor `.cshtml` views organized by controller (`Views/<Controller>/<Action>.cshtml`) and `Views/Shared/`
- `Data/` — `AppDbContext`, EF Core migrations, `DatabaseInitializer`, and `DemoDataSeeder`
- `Helpers/` — Cross-cutting helpers (`EventCapacityCalculator`, `ScheduleConflictDetector`, `PhilippineTime`, `EnumExtensions`, `BlobUploadStore`, `PosterStorage`, `ProfileImages`, `LiveUpdateTracker`, options, middleware, health/logging helpers)

## Reference feature: `EventsController`

Study `src/CCIScovery.Web/Controllers/EventsController.cs`, `src/CCIScovery.Web/Models/ViewModels/EventViewModels.cs`, and `src/CCIScovery.Web/Views/Events/` before building a new feature:

- `EventsController.cs`: Thin MVC controller using `AppDbContext` (`AsNoTracking()` for reads), SQL projections (no N+1 queries), and `TimeProvider`.
- `Helpers/EventCapacityCalculator.cs`: Pure static domain logic that is cheap to unit test without a database.
- `Models/ViewModels/EventViewModels.cs`: Immutable view models and search criteria (using C# 14 `field` normalization where appropriate).
- `Views/Events/Index.cshtml` and `Details.cshtml`: Razor views resolved automatically by ASP.NET Core MVC.

## 2-stage workflow and guardrails

CCIScovery splits delivery into **Stage 1 (Backend Tracks A & B)** and **Stage 2 (Frontend UI)** under strict scope rules:

1. **Check your Task ID and allowlist first:** Read [`docs/roadmap.md`](roadmap.md) and [`docs/feature-contracts.md`](feature-contracts.md) for your assigned Task ID (`BE-L1..L5` for Levy Delos Reyes, `BE-C1..C5` for Charles Galano, `FE-A1..A6` for Alex Berin) and edit **only** the files allowed for that task.
2. **One Task ID = One Branch = One PR:** Never combine multiple Task IDs into one branch or PR. Stop once that single task's acceptance criteria and all 5 checks pass.
3. **Anti-overengineering rule:** Use `AppDbContext` directly inside `sealed` controllers, copying `EventsController.cs`. Never add `Services/`, `Repositories/`, `Interfaces/`, `DTOs/`, MediatR, AutoMapper, FluentValidation, or unapproved NuGet packages.
4. **Standard `TempData` flash keys:** Always use `TempData["SuccessMessage"]`, `TempData["ErrorMessage"]`, and `TempData["InfoMessage"]` so shared layout alerts work uniformly across backend placeholders and polished UI views.
5. **Minimal unstyled view rule (Backend Stage 1 — Levy & Charles):**
   - Backend developers write minimal, unstyled functional `.cshtml` views using bare semantic HTML (`<h1>`, `<p>`, `<table>`, `<form>`, `<label>`, `<input>`, `<button>`) with exact `@model`, `asp-action`, `asp-for`/`name`, and antiforgery bindings so `return View(model)` and `WebApplicationFactory` integration tests pass.
   - Backend developers must **never** add `<style>` blocks, inline `style="..."`, custom CSS classes, or custom JS, and must **never** touch `wwwroot/css/`, `wwwroot/js/`, `Views/Shared/_Layout.cshtml`, or `Views/Auth/`.
   - Keep Track A (Levy: `Registrations`, `Bookmarks`, `Attendance`) and Track B (Charles: `Organizations`, `Admin`, schema evolution coordinated with Alex Berin) strictly separated. Levy never modifies `Models/` entities or `Data/Migrations/`.
6. **Frontend UI polish rule (Stage 2 — Alex Berin):**
   - Alex styles or replaces placeholder Razor views in a Stage 2 `feat/ui-<feature>` PR using the finalized UI concepts while preserving every backend `@model`, `asp-action`, `asp-for`/`name`, `TempData` key, and antiforgery token.

## Adding a new feature (step by step)

1. **Read the roadmap and feature contract first:** Check [`docs/roadmap.md`](roadmap.md) for your Task ID and file allowlist, and [`docs/feature-contracts.md`](feature-contracts.md) for your target area (`Registrations`, `Bookmarks`, `Attendance`, `Organizations`, or `Admin`).
2. **Create one branch per Task ID** from `dev`: `git checkout -b feat/<feature>-<short-description>` (or `feat/ui-<feature>` for Stage 2 UI PRs).
3. **Add view models and controller actions (Stage 1):**
   - Place view models in `src/CCIScovery.Web/Models/ViewModels/` and controllers in `src/CCIScovery.Web/Controllers/`.
   - Mark concrete controllers and view models `sealed`.
   - Use `AppDbContext` directly (no services/repositories/DTO abstractions) and pass `CancellationToken` through every async EF Core call.
   - Use `[LoggerMessage]` partial methods for structured logs; never log emails, passwords, or student numbers.
4. **Enforce security on every action:**
   - Apply `[Authorize(Policy = AppPolicies.<Policy>)]` at controller or action level.
   - Apply `[ValidateAntiForgeryToken]` on every `POST` action.
   - Re-verify record ownership on every mutation (for example a student can only cancel their own registration; an organizer can only edit their own organization's events).
5. **Add minimal functional Razor views in `Views/<Controller>/` (Stage 1):**
   - Place `<Action>.cshtml` directly in `src/CCIScovery.Web/Views/<Controller>/`. `Views/_ViewImports.cshtml` and `Views/_ViewStart.cshtml` automatically supply TagHelpers, shared namespaces, and `_Layout.cshtml`.
   - Keep backend placeholder views bare semantic HTML with exact form/route bindings and standard `TempData` flash keys; defer styling and layout polish to Alex's Stage 2 `feat/ui-<feature>` PR.
6. **Write real unit and integration tests:**
   - Pure rules go under `tests/CCIScovery.Tests/Unit/`.
   - Full HTTP + SQLite relational behavior (happy path, wrong role, missing antiforgery token, duplicate/invalid input) goes under `tests/CCIScovery.Tests/Integration/`.
7. **Format and verify before opening a PR:**
   ```powershell
   dotnet csharpier format .
   dotnet csharpier check .
   dotnet build CCIScovery.sln --configuration Release /warnaserror
   dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
   node scripts/verify-docs.mjs
   ```
