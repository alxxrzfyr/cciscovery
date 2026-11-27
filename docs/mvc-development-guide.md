# MVC Development Guide

CCIScovery uses a standard **ASP.NET Core MVC** folder layout under `src/CCIScovery.Web/`:

- `Models/` — EF Core domain entities, `Enums/`, and `ViewModels/`
- `Controllers/` — MVC controllers handling routing, authorization, queries, and commands
- `Views/` — Razor `.cshtml` views organized by controller (`Views/<Controller>/<Action>.cshtml`) and `Views/Shared/`
- `Data/` — `AppDbContext`, EF Core migrations, `DatabaseInitializer`, and `DemoDataSeeder`
- `Helpers/` — Cross-cutting helpers (`EventCapacityCalculator`, `PhilippineTime`, `EnumExtensions`, options, middleware, health/logging helpers)

## Reference feature: `EventsController`

Study `src/CCIScovery.Web/Controllers/EventsController.cs`, `src/CCIScovery.Web/Models/ViewModels/EventViewModels.cs`, and `src/CCIScovery.Web/Views/Events/` before building a new feature:

- `EventsController.cs`: Thin MVC controller using `AppDbContext` (`AsNoTracking()` for reads), SQL projections (no N+1 queries), and `TimeProvider`.
- `Helpers/EventCapacityCalculator.cs`: Pure static domain logic that is cheap to unit test without a database.
- `Models/ViewModels/EventViewModels.cs`: Immutable view models and search criteria (using C# 14 `field` normalization where appropriate).
- `Views/Events/Index.cshtml` and `Details.cshtml`: Razor views resolved automatically by ASP.NET Core MVC.

## Adding a new feature (step by step)

1. **Read the feature contract first**: Check `docs/feature-contracts.md` for your target area (`Registrations`, `Bookmarks`, `Attendance`, `Organizations`, or `Admin`).
2. **Create a feature branch** from `dev`: `git checkout -b feat/<feature>-<short-description>`.
3. **Add view models and controller actions**:
   - Place view models in `src/CCIScovery.Web/Models/ViewModels/` and controllers in `src/CCIScovery.Web/Controllers/`.
   - Mark concrete controllers and view models `sealed`.
   - Pass `CancellationToken` through every async EF Core call.
   - Use `[LoggerMessage]` partial methods for structured logs; never log emails, passwords, or student numbers.
4. **Enforce security on every action**:
   - Apply `[Authorize(Policy = AppPolicies.<Policy>)]` at controller or action level.
   - Apply `[ValidateAntiForgeryToken]` on every `POST` action.
   - Re-verify record ownership on every mutation (for example a student can only cancel their own registration; an organizer can only edit their own organization's events).
5. **Add Razor views in `Views/<Controller>/`**:
   - Place `<Action>.cshtml` directly in `src/CCIScovery.Web/Views/<Controller>/`. `Views/_ViewImports.cshtml` and `Views/_ViewStart.cshtml` automatically supply TagHelpers, shared namespaces, and `_Layout.cshtml`.
6. **Write real unit and integration tests**:
   - Pure rules go under `tests/CCIScovery.Tests/Unit/`.
   - Full HTTP + SQLite relational behavior (happy path, wrong role, missing antiforgery token, duplicate/invalid input) goes under `tests/CCIScovery.Tests/Integration/`.
7. **Format and verify before opening a PR**:
   ```powershell
   dotnet csharpier format .
   dotnet csharpier check .
   dotnet build CCIScovery.sln --configuration Release /warnaserror
   dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
   node scripts/verify-docs.mjs
   ```
