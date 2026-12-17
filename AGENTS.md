# AGENTS.md: CCIScovery Rules for Coding Agents

> **CURRENT PROJECT PHASE — IMPLEMENTATION COMPLETE (POLISH, QA & DOCS ONLY):**
> All core feature roadmap tasks (`DB-C0`, `BE-L1`..`BE-L5`, `BE-C1`..`BE-C5`, `FE-A1`..`FE-A6`) are **DONE and merged into `dev`**.
> Only **Documentation (`DOC-X1`, `DOC-X2`)** and **QA / Usability (`QA-CH1`, `QA-CH2`)** remain on the roadmap, alongside targeted **backend/frontend polishments, bug fixes, or deployment/security hardening** explicitly requested by the user.

## At a Glance

| Item | Rule |
| --- | --- |
| **Base / Default Branch** | `dev` (NEVER checkout, modify, amend, rebase, or reuse archived `feat/be-*`, `feat/fe-*`, `chore/m*`, `backup/*`, or `release/*` branches) |
| **Allowed New Branches** | `polish/<short-name>`, `fix/<short-name>`, `docs/<short-name>`, `qa/<short-name>` (created fresh from up-to-date `dev`) |
| **Stack Lock** | `.NET 10 LTS / C# 14`, EF Core 10, ASP.NET Core MVC + Identity + Serilog, SQL Server (`MSSQLLocalDB` / Azure SQL), Razor `.cshtml`, bundled Bootstrap 5, plain CSS, vanilla JS |
| **Test Suite** | **NUnit 4** (`270` tests: `50` Unit + `220` Integration with relational SQLite) |
| **Schema Lock** | 5-table MVP baseline (`AspNetUsers`, `Organizations`, `Events`, `Registrations`, `Bookmarks`) — **do not alter** without Alex Berin & Charles Galano approval |
| **Architecture Rule** | `sealed` controllers using `AppDbContext` directly — **no** `Services/`, `Repositories/`, `Interfaces/`, `DTOs/`, `MediatR`, `AutoMapper`, or `FluentValidation` |
| **Private State** | Ignore `.astack/` completely (never read, edit, create, delete, or run commands on it) |

---

## Before you edit any file (Mandatory Pre-Flight Routine)

1. **Read the relevant context first:** Check [`docs/feature-contracts.md`](docs/feature-contracts.md) (live MVC contracts), [`docs/roadmap.md`](docs/roadmap.md) (completed vs. remaining QA/Docs work), and [`docs/mvc-development-guide.md`](docs/mvc-development-guide.md) (patterns). Use existing controllers/views in `src/CCIScovery.Web/` as the working reference.
2. **State your Pre-Flight Gate explicitly before any edit:**
   - `Work Type`: `Polish` (backend/frontend), `Fix` (bug/regression), `Docs` (`DOC-X1`/`DOC-X2`), or `QA` (`QA-CH1`/`QA-CH2`)
   - `Base Branch`: `dev` (confirm you are NOT on a legacy `feat/be-*` or `feat/fe-*` branch)
   - `Target files`: exact files scoped to the user's request
   - `Out-of-scope items`: unrelated features, schema changes, and already-completed roadmap tasks you will not touch
3. **Stay strictly scoped** to the user's current request and never refactor unrelated files.

---

## Canonical team roster & ownership

| Member | Role | Owns |
| --- | --- | --- |
| **Alex Berin (`@alxxrzfyr`)** | Project Coordinator & Frontend Lead | All Razor UI & assets (`Views/**/*.cshtml`, `wwwroot/css/`, `wwwroot/js/`, `Views/Shared/_Layout.cshtml`, `Views/Shared/Error.cshtml`), GitHub repo, CI/CD, `.github/`, PR reviews, `AppDbContext` coordination, final polish & release |
| **Levy Delos Reyes** | Backend Developer (Track A — Complete) | `Registrations`, `Bookmarks` & Personal Schedule, and `Attendance` backend (`Controllers/`, `Models/ViewModels/`, `Helpers/`, NUnit tests) |
| **Charles Galano** | Backend Developer (Track B & Cloud/DB — Complete) | `Organizations` and `Admin` backend (`Controllers/`, `Models/ViewModels/`, NUnit tests) + database schema evolution (`Models/` entities & `Data/Migrations/`, coordinated with Alex Berin) + **Azure account (Azure SQL Database, SSMS & Azure App Service portal/env vars)** |
| **Xander Rodriguez** | Business Analyst & Documentation (**Active**) | `docs/` narrative alignment, user stories, requirements, COMP 019 final report (`DOC-X1`, `DOC-X2`) |
| **Charlotte Almieda** | QA Tester & Usability (**Active**) | `docs/qa-test-plan.md`, Criteria for Finals manual verification, 5+ student usability tests, bug reports (`QA-CH1`, `QA-CH2`) |

---

## Active Post-Implementation Guardrails (DO NOT violate)

1. **Legacy Branch Freeze:** Never touch, checkout, modify, amend, rebase, reuse, or push to old completed branches (`feat/be-*`, `feat/fe-*`, `chore/m*`, `backup/*`, `release/*`). Treat all legacy feature branches as archived history. Any new backend or frontend polishment must branch fresh from `dev` (`polish/<short-name>` or `fix/<short-name>`) and target `dev` via PR (e.g., `[POLISH] <Short imperative title>` or `[FIX] <Short imperative title>`).
2. **Preserve Live Contracts & Styled UI:** All Stage 1 backend contracts and Stage 2 frontend views are live. **DO NOT** re-implement finished roadmap tasks or revert styled Razor views back to unstyled placeholders. When polishing UI (`Views/`, `wwwroot/`), preserve every `@model`, `asp-action`, `asp-for`/`name`, `TempData` key (`SuccessMessage`, `ErrorMessage`, `InfoMessage`), and antiforgery binding so integration tests stay green. When polishing backend logic, preserve existing Razor view contracts and keep tests green.
3. **Anti-Overengineering Rule:** No `Services/`, `Repositories/`, `Interfaces/`, `DTOs/`, `MediatR`, `AutoMapper`, `FluentValidation`, or extra NuGet packages. Use `AppDbContext` directly in `sealed` controllers, matching existing patterns in `src/CCIScovery.Web/Controllers/`.
4. **Baseline 5-Table Schema Guardrail:** The 5-table MVP baseline (`AspNetUsers`, `Organizations`, `Events`, `Registrations`, `Bookmarks`) is locked unless Alex Berin and Charles Galano explicitly approve a schema migration. Do not add columns, tables, or EF Core migrations unilaterally (e.g., `Event.cs` intentionally has no `ReturnReason` column; Admin returns use `EventStatus.Rejected`, structured `[LoggerMessage]` audit logs, and `TempData`).
5. **Pre-Flight & Pre-Finish Gate:** Before editing, state `Work Type`, `Base Branch`, `Target files`, and `Out-of-scope items`. Before replying done, check `git status` and `git diff --stat` against your scope and run all 5 verification commands below.

---

## Client & Admin workflow invariants (DO NOT bypass)

CCIScovery has **two Client sides** (`Student` and `Organization`) and **one Moderation side** (`Administrator`):

- **Organization (Client):** creates events as `EventStatus.Draft` and submits them to `EventStatus.PendingApproval`. **NEVER** allow an `Organization` action to set `EventStatus.Approved` directly or edit another organization's events (`OrganizationId` must match; only `Verified` organizations may submit).
- **Administrator (Moderation):** verifies organizations (`Pending` → `Verified`) and approves or returns submitted events (`PendingApproval` → `Approved` or `Rejected`).
- **Student (Client):** discovers, bookmarks, and registers for `EventStatus.Approved` events only. Unapproved events (`Draft`, `PendingApproval`, `Rejected`) must remain hidden from public discovery and return `404 Not Found`.

---

## Hard boundaries (DO NOT violate)

1. **Ignore `.astack/` completely.** `.astack/` is private local coordinator state (gitignored). Never read, edit, create, delete, or run commands on `.astack/`.
2. **Do not change the database schema unilaterally.** Charles Galano owns database schema evolution (in coordination with Alex Berin) and the **Azure account** (Azure SQL Database, SSMS, and Azure App Service portal/env vars). Do **not** add tables, rename columns, or create EF Core migrations without explicit approval. Develop locally against `MSSQLLocalDB` (any temporary Azure SQL test connection string belongs only in gitignored `appsettings.Local.json`); Alex Berin owns GitHub Actions CI/CD and `.github/workflows/deploy-azure.yml` ([`docs/azure-deployment.md`](docs/azure-deployment.md)).
3. **Never commit, push, force-push, delete branches, or drop databases** without explicit user approval. Create new branches only from `dev` (`polish/<short-name>`, `fix/<short-name>`, `docs/<short-name>`, `qa/<short-name>`), title PRs `[POLISH] <Title>`, `[FIX] <Title>`, `[DOCS] <Title>`, or `[QA] <Title>`, and follow [`.github/PULL_REQUEST_TEMPLATE.md`](.github/PULL_REQUEST_TEMPLATE.md) ([`docs/git-and-pr-guide.md`](docs/git-and-pr-guide.md)). Never push directly to `prod`.
4. **Never weaken gates.** Never disable `TreatWarningsAsErrors`, `AnalysisLevel`, CSharpier, `[ValidateAntiForgeryToken]`, or `[Authorize]` attributes to silence an error.
5. **Never log or commit secrets or PII** (emails, passwords, student numbers, connection strings). Local overrides belong only in gitignored `appsettings.Local.json`.

---

## Tech stack scope guardrail (DO NOT drift)

Stay strictly inside CCIScovery's locked COMP 019 stack:

- **Backend:** ASP.NET Core MVC on **.NET 10 LTS / C# 14** (`src/CCIScovery.Web/`), EF Core 10, ASP.NET Core Identity, Serilog.
- **Database:** SQL Server (`MSSQLLocalDB` locally, Azure SQL Database in production; relational SQLite only inside `tests/CCIScovery.Tests/`).
- **Frontend:** Server-rendered **Razor `.cshtml` views**, bundled **Bootstrap 5** (`wwwroot/lib/bootstrap/`), plain **CSS** (`wwwroot/css/`), and vanilla **JavaScript** (`wwwroot/js/`).
- **Icons (only when UI icons are needed):** Prefer **Phosphor Icons** (MIT license) strictly as **inline SVGs** (e.g., via Razor partials like `_EventIcon.cshtml`) or **self-hosted static SVG assets** under `wwwroot/img/` — never via external CDN `<link>`/`<script>` tags or `npm` packages, keeping offline `MSSQLLocalDB` readiness and WCAG AA (`aria-hidden="true"` on decorative icons) intact.
- **Testing & Tooling:** NUnit 4 (`tests/CCIScovery.Tests/`), CSharpier (`dotnet-tools.json`), and zero-dependency `node scripts/verify-docs.mjs`.
- **Strictly Out of Stack (NEVER introduce):**
  - No SPA frameworks, frontend bundlers, or CSS preprocessors (no React, Vue, Angular, Svelte, Blazor, Tailwind CSS, Sass/SCSS, TypeScript, Vite, Webpack, or `package.json`/`npm` pipelines in `src/`).
  - No external CDN links for CSS, JS, or fonts in production views (`Views/`, `wwwroot/`) — keep production assets self-hosted/bundled so the offline `MSSQLLocalDB` demo works without internet.
  - No alternate ORMs, API styles, or abstractions (no Dapper, GraphQL, Minimal API rewrites, MediatR, AutoMapper, FluentValidation, or extra NuGet packages without an approved ADR in `docs/decisions/`).

---

## Repository map (Standard ASP.NET Core MVC)

| Path | Owns | Rule |
| --- | --- | --- |
| `src/CCIScovery.Web/Controllers/` | MVC controllers (`EventsController`, `AuthController`, `RegistrationsController`, `BookmarksController`, `AttendanceController`, `OrganizationsController`, `AdminController`, `ProfileController`, `LiveController`, `InfoController`, `ErrorController`) | Keep actions focused; use `AppDbContext` directly; mark `sealed`. |
| `src/CCIScovery.Web/Models/` | Domain entities, `Enums/` (`AppRoles`, `AppPolicies`, statuses), `ViewModels/` | Entities have no HTTP/MVC dependencies; ViewModels are `sealed`. |
| `src/CCIScovery.Web/Views/` | Razor `.cshtml` views (`<Controller>/<Action>.cshtml` and `Shared/`) | `Views/_ViewImports.cshtml` & `_ViewStart.cshtml` auto-apply to every view. |
| `src/CCIScovery.Web/Data/` | `AppDbContext`, migrations, `DatabaseInitializer`, `DemoDataSeeder` | Coordinate schema edits with Alex Berin and Charles Galano. |
| `src/CCIScovery.Web/Helpers/` | Calculators, time/enum helpers, options, health & security middleware | Pure or cross-cutting helpers only. |
| `tests/CCIScovery.Tests/Unit/` | Pure domain logic tests (no DB) | Fast, deterministic NUnit 4 AAA assertions in `sealed` classes. |
| `tests/CCIScovery.Tests/Integration/` | Real HTTP + relational SQLite (`WebApplicationFactory`) tests | Cover happy, wrong-role, missing-antiforgery, and invalid paths. |
| `docs/` | Roadmap, contracts, architecture, runbook, ERD, Git/PR, UI, QA, ADRs, COMP 019 guides | Start at [`docs/README.md`](docs/README.md) and [`docs/roadmap.md`](docs/roadmap.md). |

---

## Coding rules (.NET 10 LTS / C# 14)

- **Mark concrete controllers, view models, middleware, and test classes `sealed`.**
- **Use `AppDbContext` directly** inside controllers. Do **not** add generic `IRepository<T>`, service layers, or MediatR wrappers.
- **Razor views:** place `<Action>.cshtml` in `Views/<Controller>/` with full `@model CCIScovery.Web.Models.ViewModels.<ViewModel>` namespaces, `@PhilippineTime.ToLocal(...)` for dates, and `@value.Label()` for enums.
- **Queries:** use `AsNoTracking()` for reads, project to view models in SQL (no N+1 loops), bound list pages (`PageSize = 12` for public/student feeds; `PageSize = 25` for organizer/admin tables), and pass `CancellationToken`.
- **Security:**
  - Every `POST` action MUST have `[ValidateAntiForgeryToken]`.
  - Every non-public controller/action MUST use `[Authorize(Policy = AppPolicies.<Policy>)]`.
  - Re-verify record ownership on every mutation (student owns registration/bookmark; organizer owns `OrganizationId`).
  - Guard redirects with `Url.IsLocalUrl(...)` and external URLs with `Uri.TryCreate(..., UriKind.Absolute)` + `Uri.UriSchemeHttps`.
  - Public registration MUST enforce least privilege: `/Auth/Register` MUST always assign `AppRoles.Student`, `/Auth/RegisterOrganization` MUST atomically create an `OrganizationStatus.Pending` organization + `AppRoles.Organization` user (never `AppRoles.Administrator`), and both MUST check `IdentityResult.Succeeded` and roll back on failure.
  - Keep `Database:SeedDemoData` and `Database:AutoMigrate` set to `false` in `appsettings.json`.
- **Logging, culture & docs:** use `[LoggerMessage]` partial methods (`CA1848`); pass `CultureInfo.InvariantCulture` (`CA1305`); never leave stub markers, unfilled double-brace template tokens, or standalone placeholder words in Markdown files (enforced by `scripts/verify-docs.mjs`).
- **Central Package Management:** never put `Version="..."` in `.csproj` files; pin package versions only in `Directory.Packages.props`.

---

## Required verification commands (run from repo root `cciscovery/`)

Run all 5 commands in order after every code or doc edit, and verify `git status` / `git diff --stat` against your requested scope:

```powershell
dotnet csharpier format .
dotnet csharpier check .
dotnet build CCIScovery.sln --configuration Release /warnaserror
dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
node scripts/verify-docs.mjs
```

---

## Stop and ask instead of guessing

Stop immediately and ask the user/coordinator if a task requires:

- Changing the database schema or creating a new EF Core migration (Charles Galano & Alex Berin approval required).
- Adding a new NuGet package (requires a short ADR in `docs/decisions/` approved by Alex Berin).
- Changing authentication, password/lockout rules, or role permissions.
- Touching an archived roadmap branch instead of branching fresh from `dev`.
- Fixing the same build or test error after 2 failed attempts (report the exact error instead of guessing).
