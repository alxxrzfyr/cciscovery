# Contributing to CCIScovery

Thanks for contributing to CCIScovery. This guide covers how the team branches, formats C# code, builds vertical slices, and opens pull requests.

## Prerequisites

- .NET 10 SDK (`10.0.100` or newer `10.0.x`)
- Microsoft SQL Server LocalDB (`MSSQLLocalDB`) or SQL Server
- Git (`2.40+`)
- Node.js 22+ (for running `node scripts/verify-docs.mjs`)

After cloning, run `dotnet tool restore` from the repository root to install the pinned local `dotnet-ef` and `csharpier` tools. Full setup steps live in [`docs/runbook.md`](docs/runbook.md).

## Workflow

1. All core roadmap implementation tasks (`BE-L1`..`BE-L5`, `BE-C1`..`BE-C5`, `FE-A1`..`FE-A6`) are **complete and merged into `dev`** (see [`docs/roadmap.md`](docs/roadmap.md)). Remaining work is Documentation (`DOC-X1..X2`), QA (`QA-CH1..CH2`), and targeted polishments or bug fixes.
2. Sync `dev` (default branch) and create a **fresh** branch from it — **never** checkout or reuse archived `feat/be-*` or `feat/fe-*` branches:
   - Polish: `polish/<short-name>`
   - Bug fix: `fix/<short-name>`
   - Documentation: `docs/<short-name>` (for example `docs/doc-x1-comp019-alignment`)
   - QA: `qa/<short-name>` (for example `qa/qa-ch1-finals-verification`)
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
6. Open a pull request against `dev` titled `[<TAG>] <Short imperative title>` (for example `[POLISH] Refine event card spacing`, `[FIX] Guard empty attendance token`, or `[DOC-X1] Align COMP 019 mapping`) using [`.github/PULL_REQUEST_TEMPLATE.md`](.github/PULL_REQUEST_TEMPLATE.md). Keep each PR tightly scoped and record only checks you actually ran. See [`docs/git-and-pr-guide.md`](docs/git-and-pr-guide.md) for the full branch commands and a filled PR example.

## Schema changes

Database schema evolution (`Models/` entities and `Data/Migrations/`) is owned by **Charles Galano**, coordinated with **Alex Berin** (`AppDbContext.cs`). Other contributors must not add tables, rename columns, or create EF Core migrations unless assigned an approved schema Task ID in [`docs/roadmap.md`](docs/roadmap.md).

If you are executing an authorized schema change:

1. Create a descriptive migration: `dotnet ef migrations add <MigrationName> --project src/CCIScovery.Web --output-dir Data/Migrations`.
2. Test it against local `MSSQLLocalDB` with `dotnet ef database update --project src/CCIScovery.Web`.
3. Never edit or delete a migration that has already been merged to `dev` or `prod`.
4. Note the migration name in your PR's `Changes` and `Additional Notes` sections.
