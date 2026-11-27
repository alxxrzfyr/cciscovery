# Team Workflow

## Team roles and ownership

CCIScovery is developed by the five-member AppDev Group for **COMP 019 – Applications Development and Emerging Technologies** (PUP CCIS – Main Campus).

| Member | Brief role | Track / Secondary focus | Primary repository ownership |
| --- | --- | --- | --- |
| **Alex Berin** (`@alxxrzfyr`) | Project Coordinator & Frontend Lead | All Frontend UI & App Service | All Razor UI & assets (`Views/**/*.cshtml`, `wwwroot/css/`, `wwwroot/js/`, `Views/Shared/_Layout.cshtml`) implementing finalized UI concepts, plus GitHub repo, CI/CD, `.github/`, PR reviews, Azure App Service hosting, and `AppDbContext` coordination |
| **Levy Delos Reyes** | Backend Developer | Track A: Student Journey & Attendance | `Registrations`, `Bookmarks` & Personal Schedule, and `Attendance` backend (`Controllers/`, `Models/ViewModels/`, pure `Helpers/`, minimal unstyled placeholder views, and xUnit tests) |
| **Charles Galano** | Backend Developer | Track B: Organization, Admin & Database | `Organizations` and `Admin` backend (`Controllers/`, `Models/ViewModels/`, minimal unstyled placeholder views, and xUnit tests), database schema evolution (`Models/` entities & `Data/Migrations/`, coordinated with Alex Berin), and **Azure SQL Database + SSMS** setup |
| **Xander Rodriguez** | Business Analyst & Documentation | COMP 019 Alignment | `docs/` narrative alignment, user stories, requirements, and COMP 019 final report |
| **Charlotte Almieda** | QA Tester & Usability | Verification & Usability | `docs/qa-test-plan.md`, Criteria for Finals manual verification, 5+ student usability tests, and bug reports |

## 2-stage feature-sliced parallel workflow

CCIScovery uses a **2-stage feature-sliced parallel workflow** (see [`roadmap.md`](roadmap.md) and [`feature-contracts.md`](feature-contracts.md)) so backend logic and frontend UI polish move forward in parallel without merge conflicts:

- **Parallel Backend Tracks (Stage 1):**
  - **Track A (Levy Delos Reyes):** Student Journey & Attendance (`Registrations`, `Bookmarks` & Personal Schedule, `Attendance`).
  - **Track B (Charles Galano):** Organization, Admin & Schema Evolution (`Organizations`, `Admin`, plus any coordinated `Models/` or `Data/Migrations/` changes).
  - Backend PRs (`feat/<task-id>-<short-name>`, PR title `[<TASK-ID>] <Short imperative title>`) deliver controllers, view models, pure helpers (when needed), **minimal unstyled functional `.cshtml` views** (bare semantic HTML with exact `asp-action`, `asp-for`/`name`, and antiforgery bindings), and xUnit unit/integration tests. Backend developers never edit `wwwroot/css/`, `wwwroot/js/`, or `Views/Shared/_Layout.cshtml`.
- **Frontend UI Polish (Stage 2):**
  - **Alex Berin (`@alxxrzfyr`)** owns all `feat/fe-a*-<short-name>` PRs (PR title `[FE-A*] <Short imperative title>`), replacing or styling Razor views and shared assets in `Views/` and `wwwroot/` with the already-designed UI concepts while preserving every backend `@model`, `asp-action`, `asp-for`/`name`, `TempData` key, and antiforgery binding so integration tests stay green.
- **One Task ID = One Branch = One PR:** Each contributor picks one Task ID from [`roadmap.md`](roadmap.md) (`BE-L1..L5`, `BE-C1..C5`, `FE-A1..A6`, `QA-CH1..CH2`, `DOC-X1..X2`) per branch and stops once that task's acceptance criteria and all 5 checks pass.

## Git branching strategy

- **`prod`:** Protected production/demo release branch with branch rules enabled (no direct pushes, required PR review, required green CI status checks, no force-push or deletion). Receives merges only from `dev` at milestones.
- **`dev`:** Default repository branch and shared integration branch for completed features during active sprints.
- **Feature branches (`feat/<task-id>-<short-name>`):** One Task ID per branch created from `dev` in lowercase kebab-case (for example `feat/be-l1-registrations-create-cancel`, `feat/be-c1-org-draft-create-edit`, `feat/fe-a1-design-shell`).
- **Bug fix branches (`fix/<short-name>`):** Targeted fixes (optionally referencing a QA bug issue) created from `dev`.
- **Documentation branches (`docs/<task-id>-<short-name>`):** Documentation or QA Task ID updates (for example `docs/doc-x1-comp019-alignment`) created from `dev`.

## Pull request and formatting rules

1. Format all C# changes with CSharpier (`dotnet csharpier format .`) before pushing; CI fails if `dotnet csharpier check .` finds diffs.
2. Title every PR as `[<TASK-ID>] <Short imperative title>` (for example `[BE-L1] Add student registration create and cancel`), and fill out `.github/PULL_REQUEST_TEMPLATE.md` honestly (`Summary`, `Changes`, conditional `Breaking Changes` / `Screenshots`, `Testing & Verification`, `Additional Notes`). Never tick a check that did not run.
3. Keep each PR scoped to a single Task ID so teammates can review it in one sitting.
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
