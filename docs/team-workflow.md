# Team Workflow

## Team roles and ownership

CCIScovery is developed by the five-member AppDev Group for **COMP 019 – Applications Development and Emerging Technologies** (PUP CCIS – Main Campus).

| Member | Brief role | Track / Secondary focus | Primary repository ownership |
| --- | --- | --- | --- |
| **Alex Berin** (`@alxxrzfyr`) | Project Coordinator & Frontend Lead | All Frontend UI & CI/CD | All Razor UI & assets (`Views/**/*.cshtml`, `wwwroot/css/`, `wwwroot/js/`, `Views/Shared/_Layout.cshtml`) implementing finalized UI concepts, plus GitHub repo, CI/CD, `.github/`, PR reviews, and `AppDbContext` coordination |
| **Levy Delos Reyes** | Backend Developer | Track A: Student Journey & Attendance | `Registrations`, `Bookmarks` & Personal Schedule, and `Attendance` backend (`Controllers/`, `Models/ViewModels/`, pure `Helpers/`, minimal unstyled placeholder views, and xUnit tests) |
| **Charles Galano** | Backend Developer | Track B: Organization, Admin & Cloud/DB | `Organizations` and `Admin` backend (`Controllers/`, `Models/ViewModels/`, minimal unstyled placeholder views, and xUnit tests), database schema evolution (`Models/` entities & `Data/Migrations/`, coordinated with Alex Berin), and **Azure account (Azure SQL, SSMS & App Service portal/env vars)** |
| **Xander Rodriguez** | Business Analyst & Documentation | COMP 019 Alignment | `docs/` narrative alignment, user stories, requirements, and COMP 019 final report |
| **Charlotte Almieda** | QA Tester & Usability | Verification & Usability | `docs/qa-test-plan.md`, Criteria for Finals manual verification, 5+ student usability tests, and bug reports |

## Current phase: Polish, QA & Documentation

All core backend (`BE-L1..L5`, `BE-C1..C5`, `DB-C0`) and frontend (`FE-A1..A6`) roadmap slices are **complete and merged into `dev`**. Only **Documentation (`DOC-X1`, `DOC-X2`)** and **QA / Usability (`QA-CH1`, `QA-CH2`)** remain on the roadmap, plus targeted `polish/*` and `fix/*` PRs branched fresh from `dev`.

- **Legacy Branches Archived:** Never checkout, reuse, or push to completed `feat/be-*` or `feat/fe-*` branches.
- **Preserving Live Contracts:** Any backend or frontend polishment must preserve existing `@model`, `asp-action`, `asp-for`/`name`, `TempData`, and antiforgery bindings so integration tests remain green.

## Git branching strategy

- **`prod`:** Protected production/demo release branch with branch rules enabled (no direct pushes, required PR review, required green CI status checks, no force-push or deletion). Receives merges only from `dev` at milestones.
- **`dev`:** Default repository branch and shared integration branch.
- **Polish branches (`polish/<short-name>`):** Targeted backend or frontend polishments created fresh from `dev`.
- **Bug fix branches (`fix/<short-name>`):** Targeted fixes (optionally referencing a QA bug issue) created fresh from `dev`.
- **Documentation & QA branches (`docs/<short-name>`, `qa/<short-name>`):** Documentation (`DOC-X1..X2`) or QA (`QA-CH1..CH2`) updates created fresh from `dev`.
- **Completed feature branches (`feat/<task-id>-<short-name>`):** Historical roadmap branches (archived — do not reuse).

## Pull request and formatting rules

1. Format all C# changes with CSharpier (`dotnet csharpier format .`) before pushing; CI fails if `dotnet csharpier check .` finds diffs.
2. Title every PR as `[<TAG>] <Short imperative title>` (for example `[POLISH] Refine event card spacing`, `[FIX] Guard empty attendance token`, or `[DOC-X1] Align COMP 019 mapping`), and fill out `.github/PULL_REQUEST_TEMPLATE.md` honestly (`Summary`, `Changes`, conditional `Breaking Changes` / `Screenshots`, `Testing & Verification`, `Additional Notes`). Never tick a check that did not run.
3. Keep each PR tightly scoped so teammates can review it in one sitting.
4. Require at least one teammate review plus green GitHub Actions CI before merging.

## Development timeline (November 22 – December 15, 2026)

Test each slice as soon as it is built rather than deferring QA to the final week.

| Dates | Phase | Core deliverables |
| --- | --- | --- |
| **Nov 22 – 26** | Plan, foundation & pivot | Plan, design, scaffold, `InitialCreate`, Auth/RBAC, Event Discovery tracer bullet, role pivot & roadmap |
| **Nov 27 – Dec 1** | Core event lifecycle & UI foundation | Core Event Lifecycle & UI Foundation (`FE-A1..A3`, `BE-L1..L2`, `BE-C1..C3`) |
| **Dec 2 – Dec 6** | Moderation, schedule & attendance | Moderation, Bookmarks, Schedule & Attendance (`FE-A4..A5`, `BE-L3..L5`, `BE-C4..C5`) |
| **Dec 7 – Dec 12** | Attendance UI, QA & refinement | Attendance UI, QA, Usability Testing & Bug Fixes (`FE-A6`, `QA-CH1..CH2`, `DOC-X1`) |
| **Dec 13 – Dec 15** | Final preparation | Demo Freeze (`dev` -> `prod`), COMP 019 PDF (`DOC-X2`), Rehearsal & Submission before Dec 15, 2026 11:59 PM |
