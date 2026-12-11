# Contributing to CCIScovery

Thanks for contributing to CCIScovery. This guide covers how the team branches, formats C# code, builds vertical slices, and opens pull requests.

## Prerequisites

- .NET 10 SDK (`10.0.100` or newer `10.0.x`)
- Microsoft SQL Server LocalDB (`MSSQLLocalDB`) or SQL Server
- Git (`2.40+`)
- Node.js 22+ (for running `node scripts/verify-docs.mjs`)

After cloning, run `dotnet tool restore` from the repository root to install the pinned local `dotnet-ef` and `csharpier` tools. Full setup steps live in [`docs/runbook.md`](docs/runbook.md).

## Workflow

1. Check [`docs/roadmap.md`](docs/roadmap.md) for your assigned **Task ID** and file allowlist, and keep **one Task ID per branch and PR** so parallel backend and frontend tracks never overlap.
2. Sync `dev` (default branch) and branch from it using `<type>/<task-id>-<short-name>`:
   - Feature slice: `feat/<task-id>-<short-name>` (for example `feat/be-l1-registrations-create-cancel`, `feat/fe-a1-design-shell`)
   - Bug fix: `fix/<short-name>`
   - Documentation: `docs/<task-id>-<short-name>` (for example `docs/doc-x1-comp019-alignment`)
3. Follow [`docs/mvc-development-guide.md`](docs/mvc-development-guide.md) and [`docs/feature-contracts.md`](docs/feature-contracts.md) so controllers, view models, and Razor views follow standard ASP.NET Core MVC conventions under `src/CCIScovery.Web/`.
4. Write unit tests under `tests/CCIScovery.Tests/Unit/` and integration tests under `tests/CCIScovery.Tests/Integration/` covering happy, denied, and invalid paths.
5. Format all C# files with CSharpier and run the full check bar before pushing:
   ```powershell
   dotnet csharpier format .
   dotnet csharpier check .
   dotnet build CCIScovery.sln --configuration Release /warnaserror
   dotnet test CCIScovery.sln --no-build --configuration Release
   node scripts/verify-docs.mjs
   ```
6. Open a pull request against `dev` titled `[<TASK-ID>] <Short imperative title>` (for example `[BE-L1] Add student registration create and cancel`) using [`.github/PULL_REQUEST_TEMPLATE.md`](.github/PULL_REQUEST_TEMPLATE.md). Keep one Task ID per PR and record only checks you actually ran. See [`docs/git-and-pr-guide.md`](docs/git-and-pr-guide.md) for the full branch-per-task commands and a filled PR example.

## Schema changes

Database schema evolution (`Models/` entities and `Data/Migrations/`) is owned by **Charles Galano**, coordinated with **Alex Berin** (`AppDbContext.cs`). Other contributors must not add tables, rename columns, or create EF Core migrations unless assigned an approved schema Task ID in [`docs/roadmap.md`](docs/roadmap.md).

If you are executing an authorized schema change:

1. Create a descriptive migration: `dotnet ef migrations add <MigrationName> --project src/CCIScovery.Web --output-dir Data/Migrations`.
2. Test it against local `MSSQLLocalDB` with `dotnet ef database update --project src/CCIScovery.Web`.
3. Never edit or delete a migration that has already been merged to `dev` or `prod`.
4. Note the migration name in your PR's `Changes` and `Additional Notes` sections.
