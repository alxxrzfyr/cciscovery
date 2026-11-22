# AGENTS.md: CCIScovery Rules for Coding Agents

> Tuned for fast, small-context coding LLMs (flash, mini, haiku, luna, deepseek-flash, glm, kimi) and human contributors. Follow these rules literally. Keep every change inside one vertical slice, copy existing patterns instead of inventing new abstractions, and verify with all 5 commands below before replying done.

## Before you edit any file (3-step routine)

1. **Read the slice contract first**: open `src/CCIScovery.Web/Features/<YourSlice>/README.md` and use `src/CCIScovery.Web/Features/Events/` as the exact working reference.
2. **Stay inside your slice**: edit only `Features/<YourSlice>/`, `Program.cs` (only to register your scoped query/command handler), and `tests/CCIScovery.Tests/`. Do not refactor unrelated files.
3. **Run all 5 verification commands** from the repository root (`cciscovery/`) and report exact observed output only.

## Client & Admin workflow invariants (DO NOT bypass)

CCIScovery has **two Client sides** (`Student` and `Organization`) and **one Moderation side** (`Administrator`):
- **Organization (Client)**: creates events as `EventStatus.Draft` and submits them to `EventStatus.PendingApproval`. **NEVER** allow an `Organization` action to set `EventStatus.Approved` directly or edit another organization's events (`OrganizationId` must match).
- **Administrator (Moderation)**: verifies organizations (`Pending` → `Verified`) and approves or returns submitted events (`PendingApproval` → `Approved` or `Rejected`).
- **Student (Client)**: discovers, bookmarks, and registers for `EventStatus.Approved` events only. Unapproved events (`Draft`, `PendingApproval`, `Rejected`) must remain hidden from public discovery and return `404 Not Found`.

## Hard boundaries (DO NOT violate)

1. **Ignore `.astack/` completely.** `.astack/` is private local coordinator state (gitignored). Never read, edit, create, delete, or run commands on `.astack/`.
2. **Do not change the database schema unilaterally.** Charles owns database schema evolution. The current 5-table MVP baseline (`AspNetUsers`, `Organizations`, `Events`, `Registrations`, `Bookmarks`) is ready as-is. Do **not** add tables, rename columns, or create EF Core migrations unless your task explicitly assigns a schema change approved by Charles and Berin.
3. **Never commit, push, force-push, or drop databases** without explicit user approval. Use one feature branch per slice (`feat/<slice>-<short-name>` from `dev`) and [`.github/PULL_REQUEST_TEMPLATE.md`](.github/PULL_REQUEST_TEMPLATE.md) (`docs/git-and-pr-guide.md`). Never push directly to `prod`.
4. **Never weaken gates.** Never disable `TreatWarningsAsErrors`, `AnalysisLevel`, CSharpier, `[ValidateAntiForgeryToken]`, or `[Authorize]` attributes to silence an error.
5. **Never log or commit secrets or PII** (emails, passwords, student numbers, connection strings). Local overrides belong only in gitignored `appsettings.Local.json`.

## Repository map (Vertical Slice Architecture)

| Path | Owns | Rule |
| --- | --- | --- |
| `src/CCIScovery.Web/Features/<Slice>/` | Controller, Query/Command handler, ViewModels, Razor `.cshtml` views | **Put new features here.** Never create root `Controllers/`, `Models/`, or `Views/` folders. |
| `src/CCIScovery.Web/Features/Shared/` | `_Layout.cshtml`, `Error.cshtml`, `_ValidationScriptsPartial.cshtml` | Shared shell only. `Features/_ViewImports.cshtml` & `_ViewStart.cshtml` auto-apply to every slice view. |
| `src/CCIScovery.Web/Domain/` | Entities & enums (`AppRoles`, `AppPolicies`, statuses) | No HTTP/MVC dependencies. One public type per file. |
| `src/CCIScovery.Web/Infrastructure/` | `AppDbContext`, EF configurations, migrations, options, security headers, Serilog | Coordinate edits here with Berin and Charles. |
| `tests/CCIScovery.Tests/Unit/` | Pure domain logic tests (no DB) | Fast, deterministic assertions. |
| `tests/CCIScovery.Tests/Integration/` | Real HTTP + relational SQLite (`WebApplicationFactory`) tests | Cover happy, wrong-role, missing-antiforgery, and invalid paths. |
| `docs/` | Architecture, runbook, ERD, Git/PR, UI, QA, ADRs, COMP 019 guides | Start at [`docs/README.md`](docs/README.md). |

## Coding rules (.NET 10 LTS / C# 14)

- **One public type per file** in `Domain/` and `Infrastructure/`. Mark concrete controllers, handlers, view models, and test classes `sealed`.
- **Use `AppDbContext` directly** inside focused slice query/command classes registered via `builder.Services.AddScoped<T>()` in `Program.cs`. Do **not** add generic `IRepository<T>` or MediatR wrappers.
- **Razor views:** place `<Action>.cshtml` directly in `Features/<Slice>/` with full `@model CCIScovery.Web.Features.<Slice>.<ViewModel>` namespaces, `@PhilippineTime.ToLocal(...)` for dates, and `@value.Label()` for enums.
- **Queries:** use `AsNoTracking()` for reads, project to view models in SQL (no N+1 loops), bound list pages (`PageSize = 12`), and pass `CancellationToken`.
- **Security:**
  - Every `POST` action MUST have `[ValidateAntiForgeryToken]`.
  - Every non-public controller/action MUST use `[Authorize(Policy = AppPolicies.<Policy>)]`.
  - Re-verify record ownership on every mutation (student owns registration; organizer owns `OrganizationId`).
  - Guard redirects with `Url.IsLocalUrl(...)` and external URLs with `Uri.TryCreate(..., UriKind.Absolute)` + `Uri.UriSchemeHttps`.
  - Public registration MUST always assign `AppRoles.Student` and check `IdentityResult.Succeeded` (rollback on failure).
  - Keep `Database:SeedDemoData` and `Database:AutoMigrate` set to `false` in `appsettings.json`.
- **Logging, culture & docs:** use `[LoggerMessage]` partial methods (`CA1848`); pass `CultureInfo.InvariantCulture` (`CA1305`); never leave stub markers or placeholder words in Markdown files (enforced by `scripts/verify-docs.mjs`).
- **Central Package Management:** never put `Version="..."` in `.csproj` files; pin package versions only in `Directory.Packages.props`.

## Required verification commands (run from repo root `cciscovery/`)

Run all 5 commands in order after every code or doc edit:

```powershell
dotnet csharpier format .
dotnet csharpier check .
dotnet build CCIScovery.sln --configuration Release /warnaserror
dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
node scripts/verify-docs.mjs
```

## Stop and ask instead of guessing

Stop immediately and ask the user if a task requires:
- Changing the database schema or creating a new EF Core migration (Charles's domain).
- Adding a new NuGet package (requires a short ADR in `docs/decisions/`).
- Changing authentication, password/lockout rules, or role permissions.
- Fixing the same build or test error after 2 failed attempts (report the exact error instead of guessing).
