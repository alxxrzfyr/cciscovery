# Contributing to CCIScovery

> **At a Glance:** All core roadmap tasks (`DB-C0`, `BE-L1..L5`, `BE-C1..C5`, `FE-A1..A6`) are **complete and merged into `dev`**. Current contributions cover **Polish**, **Bug Fixes**, **QA (`QA-CH1..CH2`)**, and **Documentation (`DOC-X1..X2`)**. Branch fresh from `dev`, keep PRs tightly scoped, and pass all 5 verification commands before opening a PR.

| Setting | Value |
| --- | --- |
| **Base / Target Branch** | `dev` (default branch; never branch from or push to archived `feat/*` branches) |
| **Branch Prefixes** | `polish/<short-name>`, `fix/<short-name>`, `docs/<short-name>`, `qa/<short-name>` |
| **Test Framework** | NUnit 4 (`50` Unit + `220` Integration = `270` tests) |
| **Formatting & Build** | CSharpier + `.NET 10` Release build with `/warnaserror` |
| **PR Template** | [`.github/PULL_REQUEST_TEMPLATE.md`](.github/PULL_REQUEST_TEMPLATE.md) |

---

## Prerequisites

- .NET 10 SDK (`10.0.100` or newer `10.0.x`)
- Microsoft SQL Server LocalDB (`MSSQLLocalDB`) or SQL Server
- Git (`2.40+`)
- Node.js 22+ (for running `node scripts/verify-docs.mjs`)

After cloning, run `dotnet tool restore` from the repository root to install the pinned local `dotnet-ef` and `csharpier` tools. Full setup steps live in [`docs/runbook.md`](docs/runbook.md).

---

## Workflow

1. **Confirm current phase:** Core implementation tasks (`DB-C0`, `BE-L1..L5`, `BE-C1..C5`, `FE-A1..A6`) are **done and merged into `dev`** (see [`docs/roadmap.md`](docs/roadmap.md)). Remaining work is Documentation (`DOC-X1..X2`), QA (`QA-CH1..CH2`), and targeted polishments or bug fixes.
2. **Create a fresh branch from `dev`** — **never** checkout or reuse archived `feat/be-*` or `feat/fe-*` branches:
   - Polish: `polish/<short-name>`
   - Bug fix: `fix/<short-name>`
   - Documentation: `docs/<short-name>` (for example `docs/doc-x1-comp019-alignment`)
   - QA: `qa/<short-name>` (for example `qa/qa-ch1-finals-verification`)
3. **Follow live contracts and conventions:** Read [`docs/mvc-development-guide.md`](docs/mvc-development-guide.md), [`docs/frontend-ui-guide.md`](docs/frontend-ui-guide.md), and [`docs/feature-contracts.md`](docs/feature-contracts.md) so controllers, view models, and Razor views preserve existing `@model`, `asp-action`, `asp-for`/`name`, `TempData`, and antiforgery bindings under `src/CCIScovery.Web/`.
4. **Update or add NUnit 4 tests** under `tests/CCIScovery.Tests/Unit/` and `tests/CCIScovery.Tests/Integration/` when behavior changes, covering happy, denied, and invalid paths.
5. **Format and run all 5 verification commands** before pushing:
   ```powershell
   dotnet csharpier format .
   dotnet csharpier check .
   dotnet build CCIScovery.sln --configuration Release /warnaserror
   dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
   node scripts/verify-docs.mjs
   ```
6. **Open a pull request against `dev`** titled `[<TAG>] <Short imperative title>` (for example `[POLISH] Refine event card spacing`, `[FIX] Guard empty attendance token`, `[DOC-X1] Align COMP 019 mapping`, or `[QA-CH1] Record Finals manual test results`) using [`.github/PULL_REQUEST_TEMPLATE.md`](.github/PULL_REQUEST_TEMPLATE.md). Record only checks you actually ran. See [`docs/git-and-pr-guide.md`](docs/git-and-pr-guide.md) for full Git commands and a filled PR example.

---

## Schema changes

The 5-table MVP baseline (`AspNetUsers`, `Organizations`, `Events`, `Registrations`, `Bookmarks`) is locked. Database schema evolution (`Models/` entities and `Data/Migrations/`) is owned by **Charles Galano**, coordinated with **Alex Berin** (`AppDbContext.cs`). Contributors must not add tables, rename columns, or create EF Core migrations without explicit approval from Charles Galano and Alex Berin.

If you are executing an authorized schema change:

1. Create a descriptive migration: `dotnet ef migrations add <MigrationName> --project src/CCIScovery.Web --output-dir Data/Migrations`.
2. Test it against local `MSSQLLocalDB` with `dotnet ef database update --project src/CCIScovery.Web`.
3. Never edit or delete a migration that has already been merged to `dev` or `prod`.
4. Note the migration name in your PR's `Changes` and `Additional Notes` sections.
