# Vertical Slicing Guide

CCIScovery organizes application features by **vertical slice** under `src/CCIScovery.Web/Features/<Feature>/`. Each slice owns everything needed for one user-facing capability (controller, query/command handler, view models, and Razor views), so teammates can build in parallel with minimal merge conflicts.

## Reference slice: `Features/Events/`

Study `src/CCIScovery.Web/Features/Events/` before building a new slice:

- `EventsController.cs`: Thin MVC controller handling HTTP routing, model binding, and HTTP status codes (`200`, `404`).
- `ListEventsQuery.cs` and `EventDetailsQuery.cs`: Focused `sealed` handlers using `AppDbContext` (`AsNoTracking()` for reads), SQL projections (no N+1 queries), and `TimeProvider`.
- `EventCapacityCalculator.cs`: Pure static domain logic that is cheap to unit test without a database.
- `EventViewModels.cs`: Immutable view models and search criteria (using C# 14 `field` normalization where appropriate).
- `Index.cshtml` and `Details.cshtml`: Razor views resolved automatically by `FeatureViewLocationExpander`.

## Adding a new vertical slice (step by step)

1. **Read the slice contract README first**: Check the existing spec in your target folder:
   - `src/CCIScovery.Web/Features/Registrations/README.md`
   - `src/CCIScovery.Web/Features/Bookmarks/README.md`
   - `src/CCIScovery.Web/Features/Attendance/README.md`
   - `src/CCIScovery.Web/Features/Organizations/README.md`
   - `src/CCIScovery.Web/Features/Admin/README.md`
2. **Create a feature branch** from `dev`: `git checkout -b feat/<slice>-<short-description>`.
3. **Add focused handlers and view models** inside `Features/<Slice>/`:
   - Mark concrete controllers, handlers, and view models `sealed`.
   - Pass `CancellationToken` through every async EF Core call.
   - Use `[LoggerMessage]` partial methods for structured logs; never log emails, passwords, or student numbers.
4. **Register scoped handlers** in `src/CCIScovery.Web/Program.cs` (for example `builder.Services.AddScoped<RegisterForEventCommand>();`).
5. **Enforce security on every action**:
   - Apply `[Authorize(Policy = AppPolicies.<Policy>)]` at controller or action level.
   - Apply `[ValidateAntiForgeryToken]` on every `POST` action.
   - Re-verify record ownership on every mutation (for example a student can only cancel their own registration; an organizer can only edit their own organization's events).
6. **Add Razor views beside the controller**:
   - Place `<Action>.cshtml` directly in `Features/<Slice>/`. `Features/_ViewImports.cshtml` and `Features/_ViewStart.cshtml` automatically supply TagHelpers and `_Layout.cshtml`.
7. **Write real unit and integration tests**:
   - Pure rules go under `tests/CCIScovery.Tests/Unit/`.
   - Full HTTP + SQLite relational behavior (happy path, wrong role, missing antiforgery token, duplicate/invalid input) goes under `tests/CCIScovery.Tests/Integration/`.
8. **Format and verify before opening a PR**:
   ```powershell
   dotnet csharpier format .
   dotnet build CCIScovery.sln --configuration Release /warnaserror
   dotnet test CCIScovery.sln --no-build --configuration Release
   ```
