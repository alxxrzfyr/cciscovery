# Team Workflow

> **At a Glance:** Developed by the 5-member AppDev Group for **COMP 019 – Applications Development and Emerging Technologies** (PUP CCIS – Main Campus). Core implementation is **complete on `dev`** (`288` NUnit 4 tests). Documentation is led by **Xander Rodriguez**, QA results live inside [`docs/qa-test-plan.md`](qa-test-plan.md) (**Charlotte Almieda**), and engineering polish/fixes use targeted **`polish/*` / `fix/*`** PRs branched fresh from `dev`.

| Key | Value |
| --- | --- |
| **Current Phase** | Polish, QA (inside docs) & Documentation |
| **Default / Integration Branch** | `dev` (`prod` receives merges from `dev` at milestones) |
| **Active Branches** | `polish/*`, `fix/*`, `docs/*`, `qa/*` (archived `feat/*` branches are frozen) |
| **Test & Format Gate** | CSharpier + Release `/warnaserror` + NUnit 4 (`288` tests) + `node scripts/verify-docs.mjs` |

---

## Team roles and ownership

| Member | Brief role | Track / Secondary focus | Primary repository ownership |
| --- | --- | --- | --- |
| **Alex Berin** (`@alxxrzfyr`) | Project Coordinator & Frontend Lead | All Frontend UI & CI/CD | All Razor UI & assets (`Views/**/*.cshtml`, `wwwroot/css/`, `wwwroot/js/`, `Views/Shared/_Layout.cshtml`) implementing finalized UI concepts, plus GitHub repo, CI/CD, `.github/`, PR reviews, and `AppDbContext` coordination |
| **Levy Delos Reyes** | Backend Developer | Track A: Student Journey & Attendance (**Done**) | `Registrations`, `Bookmarks` & Personal Schedule, and `Attendance` backend (`Controllers/`, `Models/ViewModels/`, pure `Helpers/`, and NUnit tests) |
| **Charles Galano** | Backend Developer | Track B: Organization, Admin & Cloud/DB (**Done**) | `Organizations` and `Admin` backend (`Controllers/`, `Models/ViewModels/`, and NUnit tests), database schema evolution (`Models/` entities & `Data/Migrations/`, coordinated with Alex Berin), and **Azure account (Azure SQL, SSMS & App Service portal/env vars)** |
| **Xander Rodriguez** | Business Analyst & Documentation Lead (**Active**) | COMP 019 Alignment | `docs/` narrative alignment, user stories, requirements, and COMP 019 final report |
| **Charlotte Almieda** | QA Tester & Usability (**Active**) | Verification & Usability | Functional QA execution, 5+ student usability tests, and defect reports recorded inside `docs/qa-test-plan.md` |

---

## Current phase: Polish, QA & Documentation

All core backend (`BE-L1..L5`, `BE-C1..C5`, `DB-C0`) and frontend (`FE-A1..A6`) roadmap slices are **complete and merged into `dev`**. **Xander Rodriguez** leads project documentation, and **Charlotte Almieda**'s QA verification and defect records live directly inside [`docs/qa-test-plan.md`](qa-test-plan.md), alongside targeted `polish/*` and `fix/*` PRs branched fresh from `dev`.

- **Legacy Branches Archived:** Never checkout, reuse, or push to completed `feat/be-*` or `feat/fe-*` branches.
- **Preserving Live Contracts:** Any backend or frontend polishment must preserve existing `@model`, `asp-action`, `asp-for`/`name`, `TempData`, and antiforgery bindings so integration tests remain green.

---

## Git branching strategy

- **`prod`:** Protected production/demo release branch with branch rules enabled (no direct pushes, required PR review, required green CI status checks, no force-push or deletion). Receives merges only from `dev` at milestones.
- **`dev`:** Default repository branch and shared integration branch.
- **Polish branches (`polish/<short-name>`):** Targeted backend or frontend polishments created fresh from `dev`.
- **Bug fix branches (`fix/<short-name>`):** Targeted fixes (optionally referencing a QA bug issue) created fresh from `dev`.
- **Documentation & QA branches (`docs/<short-name>`, `qa/<short-name>`):** Documentation (`DOC-X1..X2`) or QA (`QA-CH1..CH2`) updates created fresh from `dev`.
- **Completed feature branches (`feat/<task-id>-<short-name>`):** Historical roadmap branches (archived — do not reuse).

---

## Pull request and formatting rules

1. Format all C# changes with CSharpier (`dotnet csharpier format .`) and run all 5 verification commands (`dotnet csharpier check .`, `dotnet build CCIScovery.sln --configuration Release /warnaserror`, `dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal`, `node scripts/verify-docs.mjs`) before pushing.
2. Title every PR as `[<TAG>] <Short imperative title>` (for example `[POLISH] Refine event card spacing`, `[FIX] Guard empty attendance token`, `[DOC-X1] Align COMP 019 mapping`, or `[QA-CH1] Record Finals manual test results`), and fill out `.github/PULL_REQUEST_TEMPLATE.md` honestly (`Summary`, `Changes`, conditional `Breaking Changes` / `Screenshots`, `Testing & Verification`, `Additional Notes`). Never tick a check that did not run.
3. Keep each PR tightly scoped so teammates can review it in one sitting.
4. Require at least one teammate review plus green GitHub Actions CI before merging.

---

## Development timeline (November 22 – December 15, 2026)

| Dates | Phase | Core deliverables |
| --- | --- | --- |
| **Nov 22 – 26** | Plan, foundation & pivot | Plan, design, scaffold, `InitialCreate`, Auth/RBAC, Event Discovery tracer bullet, role pivot & roadmap |
| **Nov 27 – Dec 1** | Core event lifecycle & UI foundation | Core Event Lifecycle & UI Foundation (`FE-A1..A3`, `BE-L1..L2`, `BE-C1..C3`) |
| **Dec 2 – Dec 6** | Moderation, schedule & attendance | Moderation, Bookmarks, Schedule & Attendance (`FE-A4..A5`, `BE-L3..L5`, `BE-C4..C5`) |
| **Dec 7 – Dec 12** | Attendance UI, QA & refinement | Attendance UI, QA, Usability Testing & Bug Fixes (`FE-A6`, `QA-CH1..CH2`, `DOC-X1`) |
| **Dec 13 – Dec 15** | Final preparation | Demo Freeze (`dev` -> `prod`), COMP 019 PDF (`DOC-X2`), Rehearsal & Submission before Dec 15, 2026 11:59 PM |
