# CCIScovery Implementation Roadmap (Nov 27 – Dec 15, 2026)

> **Status: Core Engineering Implementation Complete (Polish, QA & Documentation Phase)**
> All backend, frontend, and cloud setup roadmap tasks (`DB-C0`, `BE-L1`..`BE-L5`, `BE-C1`..`BE-C5`, `FE-A1`..`FE-A6`) are **completed and merged into `dev`**.

## At a Glance

| Item | Current State |
| --- | --- |
| **Default / Base Branch** | `dev` (all `feat/be-*` and `feat/fe-*` branches are archived — never reuse them) |
| **Active Roadmap Tasks** | `DOC-X1`, `DOC-X2` (Xander Rodriguez) and `QA-CH1`, `QA-CH2` (Charlotte Almieda) |
| **Completed Engineering** | `DB-C0`, `BE-L1..L5`, `BE-C1..C5`, `FE-A1..A6` (live on `dev`) |
| **Automated Test Suite** | **NUnit 4** (`270` tests: `50` Unit + `220` Integration) |
| **New Branch Prefixes** | `polish/<short-name>`, `fix/<short-name>`, `docs/<short-name>`, `qa/<short-name>` |

This roadmap records the completed implementation slices and tracks the remaining QA, documentation, and final release work aligned with [`../AGENTS.md`](../AGENTS.md), [`feature-contracts.md`](feature-contracts.md), [`mvc-development-guide.md`](mvc-development-guide.md), [`frontend-ui-guide.md`](frontend-ui-guide.md), [ADR 0004](decisions/0004-standard-mvc-folder-structure.md), [ADR 0005](decisions/0005-azure-blob-storage-for-uploads.md), and [ADR 0006](decisions/0006-nunit-test-framework.md).

---

## 1. Canonical Team Roster & Current Focus

| Member | Role | Current Phase Focus |
| --- | --- | --- |
| **Alex Berin (`@alxxrzfyr`)** | Project Coordinator & Frontend Lead | Final UI/backend polishments (`polish/*`, `fix/*` from `dev`), PR reviews, CI/CD, `dev` → `prod` release & demo freeze |
| **Levy Delos Reyes** | Backend Developer (Track A — **Done**) | `BE-L1`..`BE-L5` complete; on standby for QA bug fixes if needed |
| **Charles Galano** | Backend Developer (Track B & Cloud/DB — **Done**) | `DB-C0`, `BE-C1`..`BE-C5` complete; Azure SQL / App Service support & QA bug fixes if needed |
| **Xander Rodriguez** | Business Analyst & Documentation (**Active**) | `DOC-X1`, `DOC-X2`: `docs/` narrative alignment, user stories, requirements, COMP 019 final report & PDF export |
| **Charlotte Almieda** | QA Tester & Usability (**Active**) | `QA-CH1`, `QA-CH2`: `docs/qa-test-plan.md`, Criteria for Finals manual verification, 5+ student usability tests, bug reports |

---

## 2. Active Work Remaining (Documentation, QA & Final Release)

### Xander Rodriguez & Charlotte Almieda — Documentation & QA (`DOC-X1`..`DOC-X2`, `QA-CH1`..`QA-CH2`)

| Task ID | Status | Window | Owner | Scope & Deliverables | Done When |
| --- | --- | --- | --- | --- | --- |
| `DOC-X1` | **Active** | Dec 1 – Dec 10 | Xander Rodriguez | Formal COMP 019 report drafting in **Google Docs** (using repo `docs/` as technical reference) + repo alignment (`docs/comp019-mapping.md`, `docs/architecture.md`, `docs/database-schema.md`, `README.md`) | Google Docs sections, user stories, requirements traceability, and implemented MVC workflows align with live code and pass `node scripts/verify-docs.mjs` |
| `QA-CH1` | **Active** | Dec 9 – Dec 12 | Charlotte Almieda | Criteria for Finals QA matrix (`docs/qa-test-plan.md`): end-to-end role checks (`Student`, `Organization`, `Administrator`), boundary validation, and regression logging | Every feature slice verified against acceptance criteria with all defects logged and re-tested |
| `QA-CH2` | **Active** | Dec 9 – Dec 12 | Charlotte Almieda | 5+ student usability tests & responsive/accessibility audit (`375px` viewport, keyboard navigation, contrast) | Usability findings documented in `docs/qa-test-plan.md` and critical UX issues resolved before demo freeze |
| `DOC-X2` | **Active** | Dec 11 – Dec 14 | Xander Rodriguez | COMP 019 final report compilation & PDF export from **Google Docs** | Final submission PDF matches frozen `prod` demo and passes documentation review |

---

## 3. Post-Implementation Polish / Fix / Docs Prompt Template (For AI Agents)

Use this template when asking an AI agent to apply a targeted backend polish, frontend polish, QA bug fix, or documentation update. Do **not** use the legacy `BE-L*` / `BE-C*` / `FE-A*` Stage 1/Stage 2 task prompts.

```text
Read AGENTS.md, docs/roadmap.md, and docs/feature-contracts.md first.

Pre-Flight Gate:
- Work Type: <Polish | Fix | Docs | QA>
- Base Branch: dev (fresh branch: <polish|fix|docs|qa>/<short-name>; NEVER touch archived feat/be-* or feat/fe-* branches; do NOT commit or push)
- Target files: <EXACT_FILES>
- Out-of-scope: completed roadmap tasks (BE-L1..L5, BE-C1..C5, FE-A1..A6), unrelated features, and unilateral DB schema/migration changes.

Task:
<Describe the exact polish, bug fix, QA update, or documentation change.>

Rules:
1. Preserve all live MVC contracts (@model, asp-action, asp-for/name, TempData keys, antiforgery) and styled Razor views.
2. Keep controllers, view models, and tests sealed; use AppDbContext directly (no Services/Repositories/MediatR).
3. Update or add NUnit 4 tests if behavior changes.
4. Before replying done, check git status and git diff --stat against Target files, then run all 5 verification commands in order:
   dotnet csharpier format .
   dotnet csharpier check .
   dotnet build CCIScovery.sln --configuration Release /warnaserror
   dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
   node scripts/verify-docs.mjs
```

---

## 4. Completed Engineering Roadmap (Archived — Do Not Reuse Branches)

All tasks below are **Done and merged into `dev`**. Their historical branches (`feat/fe-*`, `feat/be-*`) are archived and must **not** be checked out or reused for new polishments.

### Alex Berin — Frontend Lead (`FE-A1`..`FE-A6`) — All Done

| Task ID | Status | Archived Branch | Scope Summary |
| --- | --- | --- | --- |
| `FE-A1` | **Done** | `feat/fe-a1-design-shell` | Design system foundation & shared shell (`site.css`, `app-shell.css`, `site.js`, `_Layout.cshtml`, `Error.cshtml`) |
| `FE-A2` | **Done** | `feat/fe-a2-events-discovery` | Public Event Discovery & Details UI (`Views/Events/Index.cshtml`, `Details.cshtml`, `events.css`) |
| `FE-A3` | **Done** | `feat/fe-a3-auth-pages` | Auth & Access Denied UI (`Views/Auth/Login.cshtml`, `Register.cshtml`, `RegisterOrganization.cshtml`, `AccessDenied.cshtml`, `auth-register.js`) |
| `FE-A4` | **Done** | `feat/fe-a4-student-workspace` | Student Workspace UI (`Registrations/Mine`, `Bookmarks/Mine`, `Bookmarks/Schedule`, `Profile/Index`, `workspace.css`) |
| `FE-A5` | **Done** | `feat/fe-a5-org-admin-workspaces` | Organization & Admin Workspace UI (`Views/Organizations/*.cshtml`, `Views/Admin/*.cshtml`, `operations.css`) |
| `FE-A6` | **Done** | `feat/fe-a6-attendance-polish` | Attendance QR Ticket & Scanner UI + responsive `375px` & WCAG AA polish |

### Levy Delos Reyes — Backend Track A (`BE-L1`..`BE-L5`) — All Done

| Task ID | Status | Archived Branch | Scope Summary |
| --- | --- | --- | --- |
| `BE-L1` | **Done** | `feat/be-l1-registrations-create-cancel` | Student Registration Create & Cancel (`RegistrationsController`, `RegistrationViewModels`, `RegistrationsTests`) |
| `BE-L2` | **Done** | `feat/be-l2-registrations-mine-hook` | My Registrations + Event Details Status Hook (`Registrations/Mine`, `Events/Details` flags) |
| `BE-L3` | **Done** | `feat/be-l3-bookmarks-toggle-mine` | Bookmarks Toggle & My Bookmarks (`BookmarksController`, `BookmarkViewModels`, `BookmarksTests`) |
| `BE-L4` | **Done** | `feat/be-l4-bookmarks-schedule-conflicts` | Personal Schedule (`/Schedule`) & `ScheduleConflictDetector` unit/integration tests |
| `BE-L5` | **Done** | `feat/be-l5-attendance-qr-checkin` | Attendance QR Ticket & Organizer Check-In (`AttendanceController`, `AttendanceViewModels`, `AttendanceTests`) |

### Charles Galano — Backend Track B & Azure SQL Setup (`DB-C0`, `BE-C1`..`BE-C5`) — All Done

| Task ID | Status | Archived Branch | Scope Summary |
| --- | --- | --- | --- |
| `DB-C0` | **Done** | *(Azure Portal + local config)* | Azure SQL Server + `CCIScoveryDb`, App Service & SSMS setup (`docs/azure-deployment.md`) |
| `BE-C1` | **Done** | `feat/be-c1-org-draft-create-edit` | Organization Dashboard & Create/Edit Draft Event (`OrganizationsController`, `OrganizationsTests`) |
| `BE-C2` | **Done** | `feat/be-c2-org-submit-participants-profile` | Organization Submit Event, Participants & Profile |
| `BE-C3` | **Done** | `feat/be-c3-admin-events-moderation` | Admin Event Approval & Return Queue (`AdminController`, `AdminTests`, 5-table baseline audit logs) |
| `BE-C4` | **Done** | `feat/be-c4-admin-org-verification` | Admin Organization Verification (`Pending` → `Verified`) |
| `BE-C5` | **Done** | `feat/be-c5-admin-user-roles` | Admin User & Role Management (with self-demotion guard) |

---

## 5. Milestone Schedule (Nov 27 – Dec 15, 2026)

| Dates | Milestone | Status | Task IDs / Deliverables |
| --- | --- | --- | --- |
| **Nov 27 – Dec 1** | **Core Event Lifecycle & UI Foundation** | **Done** | `FE-A1`, `FE-A2`, `FE-A3`, `BE-L1`, `BE-L2`, `BE-C1`, `BE-C2`, `BE-C3` |
| **Dec 2 – Dec 6** | **Moderation, Bookmarks, Schedule & Attendance** | **Done** | `FE-A4`, `FE-A5`, `BE-L3`, `BE-L4`, `BE-L5`, `BE-C4`, `BE-C5` |
| **Dec 7 – Dec 12** | **Attendance UI, QA, Usability Testing & Bug Fixes** | **In Progress (QA & Docs)** | `FE-A6` (**Done**); `QA-CH1`, `QA-CH2`, `DOC-X1` (**Active**); targeted `polish/*` & `fix/*` from `dev` |
| **Dec 13 – Dec 15** | **Demo Freeze & Final Submission** | **Upcoming** | `DOC-X2`, `dev` → `prod` merge, Azure cutover, rehearsal & COMP 019 PDF submission before Dec 15, 2026 11:59 PM |
