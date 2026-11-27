# CCIScovery Implementation Roadmap (Nov 27 – Dec 15, 2026)

This roadmap breaks CCIScovery's remaining scope into strict, single-task PRs aligned with [`../AGENTS.md`](../AGENTS.md), [`feature-contracts.md`](feature-contracts.md), [`mvc-development-guide.md`](mvc-development-guide.md), [`frontend-ui-guide.md`](frontend-ui-guide.md), and [ADR 0004](decisions/0004-standard-mvc-folder-structure.md).

---

## 1. Canonical Team Roster & Track Ownership

| Member | Role | Owns |
| --- | --- | --- |
| **Alex Berin (`@alxxrzfyr`)** | Project Coordinator & Frontend Lead (All Frontend) | ALL Razor UI & assets (`Views/**/*.cshtml`, `wwwroot/css/`, `wwwroot/js/`, `Views/Shared/_Layout.cshtml`, `Views/Shared/Error.cshtml`), GitHub repo, CI/CD, `.github/`, PR reviews, Azure App Service hosting, `AppDbContext` coordination |
| **Levy Delos Reyes** | Backend Developer (Track A: Student Journey & Attendance) | `Registrations`, `Bookmarks` & Personal Schedule, and `Attendance` backend (`Controllers/`, `Models/ViewModels/`, pure `Helpers/`, minimal unstyled placeholder `.cshtml` views, xUnit tests) |
| **Charles Galano** | Backend Developer (Track B: Organization, Admin & Database) | `Organizations` and `Admin` backend (`Controllers/`, `Models/ViewModels/`, minimal unstyled placeholder `.cshtml` views, xUnit tests) + database schema evolution (`Models/` entities & `Data/Migrations/`, coordinated with Alex Berin) + **Azure SQL Database & SSMS setup** |
| **Xander Rodriguez** | Business Analyst & Documentation | `docs/` narrative alignment, user stories, requirements, COMP 019 final report |
| **Charlotte Almieda** | QA Tester & Usability | `docs/qa-test-plan.md`, Criteria for Finals manual verification, 5+ student usability tests, bug reports |

---

## 2. 2-Stage Feature-Sliced Parallel Workflow

Every vertical feature is delivered in two non-overlapping stages so backend logic and UI styling never collide on the same files:

1. **Contract Boundary** (locked in [`feature-contracts.md`](feature-contracts.md)):
   - Exact routes and HTTP methods (`GET`/`POST`)
   - Authorization policy (`[Authorize(Policy = AppPolicies.<Policy>)]`)
   - `POST` form input names (`name="..."` / `asp-for`)
   - `TempData` keys (`TempData["SuccessMessage"]`, `TempData["ErrorMessage"]`, `TempData["InfoMessage"]`)
   - Strongly-typed ViewModel classes/records and property shapes in `CCIScovery.Web.Models.ViewModels`
2. **Stage 1 — Backend Task PR (`feat/<task-id>-<short-name>`, Levy or Charles; PR title `[<TASK-ID>] <Short imperative title>`):**
   - Implements `sealed` Controller + `sealed` ViewModels + pure Helper (if needed) + minimal, unstyled functional `.cshtml` view + xUnit Unit & Integration tests.
   - Placeholder `.cshtml` views contain **bare semantic HTML and basic `<form>` / `<table>` elements only**, using exact `asp-action`, `asp-for`/`name`, and antiforgery so `return View(model)` and `WebApplicationFactory` integration tests pass.
   - Zero edits to CSS, JS, or `_Layout.cshtml`.
3. **Stage 2 — Frontend UI PR (`feat/<task-id>-<short-name>`, Alex Berin; PR title `[<TASK-ID>] <Short imperative title>`):**
   - Replaces and styles the Razor views in `Views/` and `wwwroot/` using finalized UI concepts.
   - Preserves every backend `@model`, `asp-action`, `asp-for`/`name`, and antiforgery binding so existing integration tests remain green.

---

## 3. Forbidden Files Matrix & 7 Strict Guardrails

### Forbidden Files Matrix

| Developer | Forbidden Files (MUST NEVER edit unless explicitly authorized by Task ID) |
| --- | --- |
| **Levy Delos Reyes** | `wwwroot/css/*`, `wwwroot/js/*`, `Views/Shared/_Layout.cshtml`, `Views/Auth/*`, `Program.cs`, `Data/AppDbContext.cs`, `Models/*.cs` (entities), `Data/Migrations/*`, `Directory.Packages.props`, `.csproj` files (exception: `BE-L5` QR package only after Alex Berin approves an ADR), **plus all Track B files:** `OrganizationsController.cs`, `AdminController.cs`, `OrganizationViewModels.cs`, `OrganizerWorkspaceViewModel.cs`, `AdminViewModels.cs`, `AdminDashboardViewModel.cs`, `OrganizationsTests.cs`, `AdminTests.cs` |
| **Charles Galano** | `wwwroot/css/*`, `wwwroot/js/*`, `Views/Shared/_Layout.cshtml`, `Views/Auth/*`, `Program.cs`, `Data/AppDbContext.cs`, `Models/*.cs` (entities), `Data/Migrations/*`, `Directory.Packages.props`, `.csproj` files (exception: coordinated schema tasks explicitly approved by Alex Berin), **plus all Track A files:** `RegistrationsController.cs`, `BookmarksController.cs`, `AttendanceController.cs`, `EventsController.cs`, `EventViewModels.cs`, `RegistrationViewModels.cs`, `BookmarkViewModels.cs`, `AttendanceViewModels.cs`, `ScheduleConflictDetector.cs`, `RegistrationsTests.cs`, `BookmarksTests.cs`, `ScheduleConflictDetectorTests.cs`, `AttendanceTests.cs` |
| **Alex Berin** | Backend business rules, EF Core write handlers, and domain calculations owned by Levy (`BE-L1`..`BE-L5`) and Charles (`BE-C1`..`BE-C5`), except `AppDbContext` coordination and preserving Stage 1 contract bindings in Stage 2 UI PRs |

### 7 Strict Guardrails for Coding Sessions

1. **One Task ID = One Branch = One PR (Hard Scope Lock):** Never implement more than one Task ID (`BE-L1`..`BE-L5`, `BE-C1`..`BE-C5`, `FE-A1`..`FE-A6`) per branch or session. Name the branch `<type>/<task-id>-<short-name>` (lowercase kebab-case, e.g., `feat/be-l1-registrations-create-cancel`) and title the PR `[<TASK-ID>] <Short imperative title>` (e.g., `[BE-L1] Add student registration create and cancel`). Stop immediately once that single task's acceptance criteria and all 5 verification commands pass.
2. **Explicit File Allowlist:** Touch ONLY the files listed under your assigned Task ID below.
3. **Minimal Unstyled View Rule (Anti-Overstyling):** Backend placeholder `.cshtml` views use bare semantic HTML only (no `<style>`, no inline `style="..."`, no custom CSS classes, no custom JS, no layout redesigns).
4. **Anti-Overengineering Rule:** No `Services/`, `Repositories/`, `Interfaces/`, `DTOs/`, `MediatR`, `AutoMapper`, `FluentValidation`, or extra NuGet packages. Use `AppDbContext` directly in `sealed` controllers, copying `src/CCIScovery.Web/Controllers/EventsController.cs`.
5. **Baseline 5-Table Schema Guardrail (`BE-C3`):** `src/CCIScovery.Web/Models/Event.cs` has **no** `ReturnReason` column in the 5-table MVP baseline (`AspNetUsers`, `Organizations`, `Events`, `Registrations`, `Bookmarks`). For `BE-C3`, set `EventStatus.Rejected`, emit a structured `[LoggerMessage]` audit log, and set a `TempData` notice instead of adding a column or EF Core migration (unless Alex Berin and Charles Galano explicitly approve a schema migration first).
6. **Mandatory Pre-Flight & Pre-Finish Gate:**
   - **Pre-Flight (before first edit):** State `Task ID`, `Owner`, `Allowed files`, and `Out-of-scope items`.
   - **Pre-Finish (before replying done):** Inspect `git status` and `git diff --stat` against the allowlist and run all 5 commands from repo root:
     ```powershell
     dotnet csharpier format .
     dotnet csharpier check .
     dotnet build CCIScovery.sln --configuration Release /warnaserror
     dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
     node scripts/verify-docs.mjs
     ```
7. **Copy-Paste Prompt Discipline:** Use the prompt template in Section 4 for every backend coding session.

---

## 4. Copy-Paste Prompt Template (For Levy & Charles)

Replace `<TASK_ID>`, `<BRANCH_NAME>`, `<OWNER>`, and `<ALLOWED_FILES>` with the exact row from Section 5 before running a coding session:

```text
Read AGENTS.md, docs/roadmap.md, docs/feature-contracts.md, docs/mvc-development-guide.md, and src/CCIScovery.Web/Controllers/EventsController.cs first.

Pre-Flight Gate:
- Task ID: <TASK_ID>
- Owner: <OWNER>
- Branch: <BRANCH_NAME> (format: feat/<task-id>-<short-name>; do NOT commit or push)
- PR Title format (when ready): [<TASK_ID>] <Short imperative title>
- Allowed files ONLY: <ALLOWED_FILES>
- Out-of-scope / Forbidden: every other file, CSS/JS/_Layout.cshtml, Services/Repositories/MediatR/DTOs, schema/migration edits, and any other Task ID.

Implement ONLY <TASK_ID> strictly following the contract in docs/feature-contracts.md:
1. Mark all concrete controllers, view models, and test classes sealed; use AppDbContext directly with AsNoTracking() on reads, SQL projections, CancellationToken, [Authorize(Policy = AppPolicies.<Policy>)], and [ValidateAntiForgeryToken] on every POST.
2. Keep placeholder .cshtml views minimal and unstyled (bare semantic HTML + exact asp-action, asp-for/name, and antiforgery only; no <style>, inline styles, custom classes, or JS).
3. Write unit and integration tests under tests/CCIScovery.Tests/ covering happy path, authorization/ownership failures, invalid state, and missing antiforgery tokens.
4. Before replying done, verify git status and git diff --stat match ONLY Allowed files, then run all 5 verification commands in order:
   dotnet csharpier format .
   dotnet csharpier check .
   dotnet build CCIScovery.sln --configuration Release /warnaserror
   dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
   node scripts/verify-docs.mjs
Stop immediately after <TASK_ID> is verified.
```

---

## 5. Per-Person Task Roadmap (Nov 27 – Dec 15, 2026)

### Alex Berin — Frontend Lead (`FE-A1`..`FE-A6`)

| Task ID | Branch | Scope & Allowed Files | Depends On | Done When |
| --- | --- | --- | --- | --- |
| `FE-A1` | `feat/fe-a1-design-shell` | Design system foundation & shared shell: `src/CCIScovery.Web/wwwroot/css/site.css`, `src/CCIScovery.Web/wwwroot/js/site.js`, `src/CCIScovery.Web/Views/Shared/_Layout.cshtml` (with `TempData["SuccessMessage"]`, `TempData["ErrorMessage"]`, `TempData["InfoMessage"]` flash alert slots), `src/CCIScovery.Web/Views/Shared/Error.cshtml` | Baseline | Finalized design tokens, responsive navbar, accessible `TempData` alerts, and styled error page pass all 5 checks |
| `FE-A2` | `feat/fe-a2-events-discovery` | Public Event Discovery & Details UI: `src/CCIScovery.Web/Views/Events/Index.cshtml`, `src/CCIScovery.Web/Views/Events/Details.cshtml` | `FE-A1` | Discovery filters, event cards, and details layout match UI concepts while preserving all `EventDiscoveryTests` |
| `FE-A3` | `feat/fe-a3-auth-pages` | Auth & Access Denied UI: `src/CCIScovery.Web/Views/Auth/Login.cshtml`, `src/CCIScovery.Web/Views/Auth/Register.cshtml`, `src/CCIScovery.Web/Views/Auth/AccessDenied.cshtml` | `FE-A1` | Login, student registration, and access-denied views match UI concepts and keep `AuthAndRbacTests` green |
| `FE-A4` | `feat/fe-a4-student-workspace` | Student Workspace UI: `src/CCIScovery.Web/Views/Registrations/Mine.cshtml`, `src/CCIScovery.Web/Views/Bookmarks/Mine.cshtml`, `src/CCIScovery.Web/Views/Bookmarks/Schedule.cshtml`, plus wiring live Register/Bookmark controls on `src/CCIScovery.Web/Views/Events/Details.cshtml` & `Index.cshtml` | `FE-A2`, `BE-L1`, `BE-L2`, `BE-L3`, `BE-L4` | All student pages styled, live Register/Cancel/Bookmark buttons wired to exact Stage 1 contracts, conflict warnings visible, integration tests green |
| `FE-A5` | `feat/fe-a5-org-admin-workspaces` | Organization & Admin Workspace UI: `src/CCIScovery.Web/Views/Organizations/*.cshtml`, `src/CCIScovery.Web/Views/Admin/*.cshtml` | `FE-A1`, `BE-C1`..`BE-C5` | Organizer dashboard, event forms, participants list, org profile, and Admin moderation queues styled while preserving all Stage 1 form bindings |
| `FE-A6` | `feat/fe-a6-attendance-polish` | Attendance QR Ticket & Scanner UI + responsive `375px` & WCAG AA final polish: `src/CCIScovery.Web/Views/Attendance/Ticket.cshtml`, `src/CCIScovery.Web/Views/Attendance/Scan.cshtml`, plus final `wwwroot/css/site.css` polish | `FE-A4`, `FE-A5`, `BE-L5` | QR ticket & scanner UI styled, `375px` mobile layout and WCAG AA contrast (`>= 4.5:1`) verified across all views |

### Levy Delos Reyes — Backend Track A (`BE-L1`..`BE-L5`)

| Task ID | Branch | Scope & Allowed Files | Depends On | Done When |
| --- | --- | --- | --- | --- |
| `BE-L1` | `feat/be-l1-registrations-create-cancel` | Student Registration Create & Cancel: `src/CCIScovery.Web/Controllers/RegistrationsController.cs` (`Create`, `Cancel`), `src/CCIScovery.Web/Models/ViewModels/RegistrationViewModels.cs`, `tests/CCIScovery.Tests/Integration/RegistrationsTests.cs` | Baseline | Uses `EventCapacityCalculator`, generates `RandomNumberGenerator` hex `CheckInToken`, handles `Cancelled` reactivation and `DbUpdateException` last-seat race, verifies ownership & `[ValidateAntiForgeryToken]` |
| `BE-L2` | `feat/be-l2-registrations-mine-hook` | My Registrations + Event Details Status Hook: `src/CCIScovery.Web/Controllers/RegistrationsController.cs` (`Mine`), `src/CCIScovery.Web/Views/Registrations/Mine.cshtml` (minimal unstyled), scoped additions to `src/CCIScovery.Web/Models/ViewModels/EventViewModels.cs` (`EventDetailViewModel`: `IsRegistered`, `CurrentRegistrationId`, `IsBookmarked`) & `src/CCIScovery.Web/Controllers/EventsController.cs` (`Details`), tests in `tests/CCIScovery.Tests/Integration/RegistrationsTests.cs` | `BE-L1` | Student sees own registrations on `/Registrations/Mine`; `Events/Details/{id}` exposes accurate `IsRegistered`, `CurrentRegistrationId`, and `IsBookmarked` flags for signed-in students |
| `BE-L3` | `feat/be-l3-bookmarks-toggle-mine` | Bookmarks Toggle & My Bookmarks: `src/CCIScovery.Web/Controllers/BookmarksController.cs` (`Toggle`, `Mine`), `src/CCIScovery.Web/Models/ViewModels/BookmarkViewModels.cs`, `src/CCIScovery.Web/Views/Bookmarks/Mine.cshtml` (minimal unstyled), `tests/CCIScovery.Tests/Integration/BookmarksTests.cs` | Baseline | Only `Approved` events bookmarked; toggle on/off works; unique violation handled cleanly; anonymous access redirects to login |
| `BE-L4` | `feat/be-l4-bookmarks-schedule-conflicts` | Personal Schedule & Time Conflict Detection: `src/CCIScovery.Web/Controllers/BookmarksController.cs` (`[HttpGet("/Schedule")]`), `src/CCIScovery.Web/Models/ViewModels/BookmarkViewModels.cs`, pure static `src/CCIScovery.Web/Helpers/ScheduleConflictDetector.cs`, `src/CCIScovery.Web/Views/Bookmarks/Schedule.cshtml` (minimal unstyled), `tests/CCIScovery.Tests/Unit/ScheduleConflictDetectorTests.cs`, `tests/CCIScovery.Tests/Integration/BookmarksTests.cs` | `BE-L1`, `BE-L3` | `/Schedule` merges bookmarked and `Confirmed` registered events ordered by `StartDateUtc` and flags overlapping time windows via unit-tested `ScheduleConflictDetector` |
| `BE-L5` | `feat/be-l5-attendance-qr-checkin` | Attendance QR Ticket & Organizer Check-In: `src/CCIScovery.Web/Controllers/AttendanceController.cs` (`Ticket`, `Scan`, `CheckIn`), `src/CCIScovery.Web/Models/ViewModels/AttendanceViewModels.cs`, `src/CCIScovery.Web/Views/Attendance/Ticket.cshtml` & `Scan.cshtml` (minimal unstyled), `tests/CCIScovery.Tests/Integration/AttendanceTests.cs`. **Package gate:** pause for Alex Berin's ADR approval before editing `Directory.Packages.props` or `.csproj` if adding a QR NuGet library | `BE-L1` | QR payload contains opaque `CheckInToken` only; student cannot view another student's ticket; organizer can scan only own org events (admin any); repeat scan returns "already checked in" without overwriting `CheckedInAtUtc` |

### Charles Galano — Backend Track B & Azure SQL Setup (`DB-C0`, `BE-C1`..`BE-C5`)

| Task ID | Branch | Scope & Allowed Files | Depends On | Done When |
| --- | --- | --- | --- | --- |
| `DB-C0` | *(No PR / Azure Portal + local config only)* | **Azure SQL Database & SSMS Setup** (Charles, optional assist from Levy; follow [`azure-deployment.md`](azure-deployment.md) Parts 1 & 5): create Azure SQL Server + `CCIScoveryDb`, enable Azure services & team IPs in firewall, connect SSMS, verify EF Core migrations via gitignored `appsettings.Local.json` (never commit secrets!), then revert `appsettings.Local.json` to LocalDB | Baseline | `CCIScoveryDb` exists on Azure SQL, tables are visible in SSMS/Query Editor, connection string is shared privately with Alex for App Service, and zero secrets are committed |
| `BE-C1` | `feat/be-c1-org-draft-create-edit` | Organization Dashboard & Create/Edit Draft Event: `src/CCIScovery.Web/Controllers/OrganizationsController.cs` (upgrade `Manage` to list org events scoped by `OrganizationId`, add `GET/POST /Organizations/Events/Create` & `Edit/{id}`), `src/CCIScovery.Web/Models/ViewModels/OrganizerWorkspaceViewModel.cs` & `src/CCIScovery.Web/Models/ViewModels/OrganizationViewModels.cs`, minimal `src/CCIScovery.Web/Views/Organizations/Manage.cshtml`, `CreateEvent.cshtml`, `EditEvent.cshtml`, `tests/CCIScovery.Tests/Integration/OrganizationsTests.cs` | Baseline | Organizer creates `Draft` events and edits only own org's `Draft` or `Rejected` events; validation enforces `EndDateUtc > StartDateUtc`, `RegistrationDeadlineUtc <= StartDateUtc`, `Capacity >= 1`, `https://` map URL |
| `BE-C2` | `feat/be-c2-org-submit-participants-profile` | Organization Submit Event, Participants & Profile: `src/CCIScovery.Web/Controllers/OrganizationsController.cs` (`POST /Organizations/Events/Submit/{id}` [Verified orgs only], `GET /Organizations/Events/Participants/{id}`, `GET/POST /Organizations/Profile`), `src/CCIScovery.Web/Models/ViewModels/OrganizationViewModels.cs`, minimal `src/CCIScovery.Web/Views/Organizations/Participants.cshtml` & `Profile.cshtml`, tests in `tests/CCIScovery.Tests/Integration/OrganizationsTests.cs` | `BE-C1` | Unverified orgs cannot submit (`PendingApproval`); organizer cannot access another org's participants or events; participants view lists `Confirmed` registrants & remaining seats |
| `BE-C3` | `feat/be-c3-admin-events-moderation` | Admin Event Approval & Return Queue: `src/CCIScovery.Web/Controllers/AdminController.cs` (`GET /Admin/Events/Pending`, `POST /Admin/Events/Approve/{id}`, `POST /Admin/Events/Return/{id}` with `[LoggerMessage]` audit logs, baseline 5-table schema without adding a `ReturnReason` column), `src/CCIScovery.Web/Models/ViewModels/AdminViewModels.cs`, minimal `src/CCIScovery.Web/Views/Admin/PendingEvents.cshtml`, `tests/CCIScovery.Tests/Integration/AdminTests.cs` | `BE-C2` | Only `PendingApproval` events can be approved (`Approved`) or returned (`Rejected`); audit logs record `EventId` without PII; non-admin POSTs are denied |
| `BE-C4` | `feat/be-c4-admin-org-verification` | Admin Organization Verification: `src/CCIScovery.Web/Controllers/AdminController.cs` (`GET /Admin/Organizations`, `POST /Admin/Organizations/Verify/{id}`), `src/CCIScovery.Web/Models/ViewModels/AdminViewModels.cs`, minimal `src/CCIScovery.Web/Views/Admin/Organizations.cshtml`, tests in `tests/CCIScovery.Tests/Integration/AdminTests.cs` | Baseline | Admin views all orgs and verifies `Pending` → `Verified`; non-admin access denied |
| `BE-C5` | `feat/be-c5-admin-user-roles` | Admin User & Role Management: `src/CCIScovery.Web/Controllers/AdminController.cs` (`GET /Admin/Users`, `POST /Admin/Users/SetRole` preventing self-demotion), `src/CCIScovery.Web/Models/ViewModels/AdminViewModels.cs`, minimal `src/CCIScovery.Web/Views/Admin/Users.cshtml`, tests in `tests/CCIScovery.Tests/Integration/AdminTests.cs` | Baseline | Admin can assign `AppRoles` cleanly; self-demotion from `Administrator` is blocked with an error notice; non-admin access denied |

### Xander Rodriguez & Charlotte Almieda — Documentation & QA (`DOC-X1`..`DOC-X2`, `QA-CH1`..`QA-CH2`)

| Task ID | Window | Owner | Scope & Deliverables | Done When |
| --- | --- | --- | --- | --- |
| `DOC-X1` | Dec 1 – Dec 10 | Xander Rodriguez | Formal COMP 019 report drafting in **Google Docs** (using repo `docs/` as technical reference) + repo alignment (`docs/comp019-mapping.md`, `docs/architecture.md`, `docs/database-schema.md`, `README.md`) | Google Docs sections, user stories, requirements traceability, and implemented MVC workflows align with live code and pass `node scripts/verify-docs.mjs` |
| `QA-CH1` | Dec 9 – Dec 12 | Charlotte Almieda | Criteria for Finals QA matrix (`docs/qa-test-plan.md`): end-to-end role checks (`Student`, `Organization`, `Administrator`), boundary validation, and regression logging | Every feature slice verified against acceptance criteria with all defects logged and re-tested |
| `QA-CH2` | Dec 9 – Dec 12 | Charlotte Almieda | 5+ student usability tests & responsive/accessibility audit (`375px` viewport, keyboard navigation, contrast) | Usability findings documented in `docs/qa-test-plan.md` and critical UX issues resolved before demo freeze |
| `DOC-X2` | Dec 11 – Dec 14 | Xander Rodriguez | COMP 019 final report compilation & PDF export from **Google Docs** | Final submission PDF matches frozen `prod` demo and passes documentation review |

---

## 6. Milestone Schedule (Nov 27 – Dec 15, 2026)

| Dates | Milestone | Task IDs Included | Exit Criteria |
| --- | --- | --- | --- |
| **Nov 27 – Dec 1** | **Core Event Lifecycle & UI Foundation** | `FE-A1`, `FE-A2`, `FE-A3`, `BE-L1`, `BE-L2`, `BE-C1`, `BE-C2`, `BE-C3` | Design shell live; students register/cancel and see status on details; organizers create/edit/submit events; admins approve/return pending events |
| **Dec 2 – Dec 6** | **Moderation, Bookmarks, Schedule & Attendance** | `FE-A4`, `FE-A5`, `BE-L3`, `BE-L4`, `BE-L5`, `BE-C4`, `BE-C5` | Bookmarks and `/Schedule` conflict detection live; QR ticket & check-in backend complete; org verification & user role management live; Student, Org, and Admin UIs styled |
| **Dec 7 – Dec 12** | **Attendance UI, QA, Usability Testing & Bug Fixes** | `FE-A6`, `QA-CH1`, `QA-CH2`, `DOC-X1` | QR ticket & scanner UI styled; `375px` and WCAG AA verified; Criteria for Finals QA pass and 5+ student usability tests completed; bugs fixed |
| **Dec 13 – Dec 15** | **Demo Freeze & Final Submission** | `DOC-X2`, `dev` → `prod` merge, Azure cutover, rehearsal | Azure App Service + Azure SQL Database live (`docs/azure-deployment.md`) with LocalDB offline fallback verified; COMP 019 PDF exported and submitted before Dec 15, 2026 11:59 PM |
