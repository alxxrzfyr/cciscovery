# Team Workflow

## Team roles and ownership

CCIScovery is developed by the five-member AppDev Group for **COMP 019 – Applications Development and Emerging Technologies** (PUP CCIS – Main Campus).

| Member | Brief role | Secondary role | Primary repository ownership |
| --- | --- | --- | --- |
| **Delos Reyes (Charles)** | Lead / Backend Developer | Database & workflows | `Domain/`, EF Core migrations, backend handlers for `Registrations`, `Bookmarks`, `Attendance`, `Organizations`, `Admin` |
| **Berin** | Project Coordinator | Backend Developer | `AppDbContext`, EF configurations, GitHub repository, CI/CD, PR & issue templates, code reviews |
| **Rodriguez (Levy)** | Documentation | Frontend Contributor | Razor views (`.cshtml`), `wwwroot/css/`, `wwwroot/js/`, responsive Bootstrap 5 UI across all slices |
| **Galano (Xander)** | Business Analyst | Documentation & UI/UX | `docs/`, `README.md`, user stories, wireframes, COMP 019 final report alignment |
| **Almieda (Charlotte)** | QA Tester | UI/UX Designer | `tests/`, `docs/qa-test-plan.md`, use cases, bug reports, usability testing |

## Git branching strategy

- **`prod`:** Protected production/demo release branch with branch rules enabled (no direct pushes, required PR review, required green CI status checks, no force-push or deletion). Receives merges only from `dev` at milestones.
- **`dev`:** Default repository branch and shared integration branch for completed vertical slices during active sprints.
- **Feature branches (`feat/<slice>-<short-name>`):** One vertical slice or tightly scoped task per branch created from `dev` (for example `feat/registrations-create-cancel`, `feat/attendance-qr-checkin`).
- **Bug fix branches (`fix/<issue>-<short-name>`):** Targeted fixes referencing a GitHub issue number created from `dev`.
- **Documentation branches (`docs/<topic>`):** Updates to `docs/`, `README.md`, or COMP 019 artifacts created from `dev`.

## Pull request and formatting rules

1. Format all C# changes with CSharpier (`dotnet csharpier format .`) before pushing; CI fails if `dotnet csharpier check .` finds diffs.
2. Fill out `.github/PULL_REQUEST_TEMPLATE.md` honestly (`Summary`, `Changes`, conditional `Breaking Changes` / `Screenshots`, `Testing & Verification`, `Additional Notes`). Never tick a check that did not run.
3. Keep each PR focused on one concern so teammates can review it in one sitting.
4. Require at least one teammate review plus green GitHub Actions CI before merging.

## Development timeline (November 22 – December 15, 2026)

Test each slice as soon as it is built rather than deferring QA to the final week.

| Dates | Phase | Core deliverables |
| --- | --- | --- |
| **Nov 22 – 25** | Plan & design | Scope, requirements, ERD, wireframes, repository scaffold, `InitialCreate` migration, Auth/RBAC, Event Discovery tracer bullet |
| **Nov 26 – Dec 2** | Core development | `Registrations` slice (create/cancel/seat availability), `Organizations` event management, `Admin` approval & verification |
| **Dec 3 – 8** | Feature integration | `Attendance` QR ticket & scanner, `Bookmarks` & personal schedule, conflict warnings, organizer & admin dashboards |
| **Dec 9 – 12** | Testing & refinement | Full Criteria for Finals QA pass, role access checks, student usability test, bug fixes, responsive UI polish |
| **Dec 13 – 15** | Final preparation | Final demo database & accounts, COMP 019 documentation PDF, rehearsal, submission before Dec 15, 2026 11:59 PM |
