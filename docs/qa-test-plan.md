# QA Test Plan

> **At a Glance — Automated & Manual QA Status**
>
> | Area | Coverage & Status | Owner / Reference |
> | --- | --- | --- |
> | **Automated NUnit 4 Suite** | **311 tests total** (`62` Unit across 7 files + `249` Integration across 18 files) | [`tests/CCIScovery.Tests/README.md`](../tests/CCIScovery.Tests/README.md) |
> | **Manual QA Verification (Inside Docs)** | Live Azure deployment walkthrough across Guest, Student, Organization, and Administrator flows (17 Dec 2026) | Charlotte Almieda (QA) / Xander Rodriguez (Docs Lead) |
> | **Student Usability Testing** | 5+ CCIS student participants completing the end-to-end journey | Charlotte Almieda (QA) / Xander Rodriguez (Docs Lead) |
>
> **5 Standing Verification Commands (PowerShell from `cciscovery/`):**
> ```powershell
> dotnet csharpier format .
> dotnet csharpier check .
> dotnet build CCIScovery.sln --configuration Release /warnaserror
> dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
> node scripts/verify-docs.mjs
> ```

---

This test plan tracks the **Criteria for Finals** from the CCIScovery project brief and consolidates both automated **NUnit 4** suites (Arrange-Act-Assert) and manual QA/usability results directly inside the repository documentation (led by **Xander Rodriguez**, Documentation Lead, with QA execution by **Charlotte Almieda**).

## Criteria for Finals verification matrix

| Criterion | Expected behavior | Automated coverage (`tests/CCIScovery.Tests/`) | Status |
| --- | --- | --- | --- |
| **Event discovery** | Students locate approved events using search, organization, category, type, and date filters; unapproved or past events never appear in public discovery | `EventDiscoveryTests`, `InfoPagesTests` | Automated (NUnit 4); manual QA (`QA-CH1`) |
| **Seat availability** | Event cards and details show live remaining seats (`Capacity - Confirmed`) and close registration when full or past deadline | `EventCapacityCalculatorTests`, `PhilippineTimeTests`, `ModelAndHelperTests`, `EventDiscoveryTests` | Automated (NUnit 4); manual QA (`QA-CH1`) |
| **Duplicate prevention** | A student cannot register for or bookmark the same event twice; check-in tokens are globally unique at the SQL layer | `DatabaseConstraintsTests`, `RegistrationsTests`, `BookmarksTests` | Automated (NUnit 4); manual QA (`QA-CH1`) |
| **Access control (RBAC)** | Anonymous users redirect to `/Auth/Login`; `Student` receives `403` on `/Admin` and `/Organizations/Manage`; `Organization` cannot access `/Admin`; public registration cannot escalate roles | `AuthAndRbacTests`, `SecurityAndRemediationTests`, `OrganizationRegistrationAndFeedTests` | Automated (NUnit 4); manual QA (`QA-CH1`) |
| **Security baseline** | Antiforgery enforced on POST forms, open redirects blocked on login, `https://` validated on venue map links, security headers (`nosniff`, CSP, etc.) present | `AuthAndRbacTests`, `HealthEndpointTests`, `SecurityAndRemediationTests` | Automated (NUnit 4); manual QA (`QA-CH1`) |
| **Registration lifecycle** | Registering decrements seats left; cancelling frees a seat; students cannot cancel others' registrations or checked-in/ended registrations | `RegistrationsTests`, `EventLifecycleIntegrationTests` | Automated (NUnit 4); manual QA (`QA-CH1`) |
| **Bookmarks & schedule** | Students toggle bookmarks on approved upcoming events and see overlap conflict warnings on `/Schedule` | `BookmarksTests`, `ScheduleConflictDetectorTests` | Automated (NUnit 4); manual QA (`QA-CH1`) |
| **QR attendance** | Organizer camera scanner and 6-character code fallback accept confirmed tokens within the check-in window (`2 hours` before start through `EndDateUtc` plus a `5 minute` post-end grace period), record `Present` once, report duplicates with the first check-in time in PHT, and distinguish invalid, wrong-event, cancelled, unknown, early, closed, and manually closed states; organizers can manually close/reopen; online events have no QR/code or scan page | `AttendanceTests`, `AttendanceWindowTests`, `DemoSeederTests` | Automated (NUnit 4); manual QA (`QA-CH1`); real-device camera QA pending |
| **Approval workflow** | Organization self-registers `Pending` and sees the Pending Administrator Approval screen on `/Organizations/Manage`; Admin verifies (unlocking the full organizer workspace and public org feed) or rejects (`Suspended`); Organizer creates `Draft` and submits `PendingApproval`; Admin approves to `Approved` or returns (`Rejected`) | `OrganizationsTests`, `AdminTests`, `EventLifecycleIntegrationTests`, `OrganizationRegistrationAndFeedTests` | Automated (NUnit 4); manual QA (`QA-CH1`) |
| **Realtime notifications & live sync** | SSE `/live/stream` pushes live version changes across roles; `/live/notifications` rejects anonymous access and delivers role-scoped, PII-free notifications for Admin, Organization, and Student | `LiveUpdatesTests`, `LiveUpdateTrackerTests` | Automated (NUnit 4) |
| **Runtime uploads & cloud readiness** | Event posters, organization logos, and student photos validate magic bytes/size, persist via `BlobUploadStore` in Azure Blob Storage (with automatic local disk fallback when unset), and pass cloud startup/configuration checks | `BlobUploadStoreTests`, `PosterUploadTests`, `ProfileTests`, `CloudReadinessTests` | Automated (NUnit 4) |
| **Usability** | At least 5 student participants complete the end-to-end student journey without facilitator help | Manual protocol below | Recorded in Docs |

---

## Functional QA Execution Report (17 Dec 2026 — Live Azure Deployment)

Manual functional QA across Guest, Student, Organization, and Administrator flows executed on `17 Dec 2026 (PHT)` against the live deployment (`17/18` event lifecycle checks passed initially; defects below have been fixed and covered by automated NUnit 4 regression tests):

| ID | Summary | Severity / Finding | Resolution & Regression Coverage |
| --- | --- | --- | --- |
| **BUG-001** | Reversed discovery dates (`DateFrom > DateTo`) returned a generic empty state | Medium | Fixed in `EventsController.Index`, `Views/Events/Index.cshtml`, `events.css`, and `site.js` (shows inline date error, preserves inputs, keeps equal dates working). Verified by `EventDiscoveryTests`. |
| **BUG-002** | Organizer could not see the administrator's return reason on returned events | Medium | Fixed via nullable `Event.ReturnReason` (`AddEventReturnReason` migration), persisted in `AdminController.Return`, cleared on resubmit/approval, and surfaced in `Organizations/Manage`, `Organizations/Events/Edit/{id}`, `Admin/Events/Details/{id}`, and `/live/notifications`. Verified by `OrganizationsTests` & `AdminTests`. |
| **BUG-003** | Attendance check-in accepted tokens 29 days before event start | Medium | Fixed via `AttendanceWindow` (`2 hours` before `StartDateUtc` through `EndDateUtc`) enforced in `AttendanceController` and `Views/Attendance/Scan.cshtml`. Verified by `AttendanceWindowTests` & `AttendanceTests`. |
| **G08** | Search submit button was visually hidden until keyboard focus | Observation | Made `.cci-sheet-search-go` always visible and reliably clickable in `Views/Events/Index.cshtml` & `events.css`. Verified by `EventDiscoveryTests`. |
| **O12** | Organizers had no delete action for `Draft`/`Rejected` events | Blocked Cleanup | Added `POST /Organizations/Events/Delete/{id:int}` (`OrganizationsController.DeleteEvent`) for `Draft`/`Rejected` events without registrations. Verified by `OrganizationsTests`. |
| **S11** | Notification read/toast keys in `localStorage`/`sessionStorage` were shared across accounts of the same role | Observation | Scoped storage keys by `${role}.${userId}` in `_Layout.cshtml` & `site.js`. |
| **Auth / Org** | Organization registration, login & workspace edge cases | High | Trimmed `Email` inputs, preserved Step 2 wizard errors, prevented unlinked-account 403 loops, added suspended-org monogram fallback on `Manage.cshtml`, and added `AdminController.Restore`. Verified by `OrganizationRegistrationAndFeedTests`, `AdminTests`, `AuthAndRbacTests`. |

---

## Student usability test protocol

Run with at least 5 CCIS student testers on a clean seeded LocalDB instance (`http://localhost:5233`):

1. **Discover**: Open `/` (or `/Events`) and filter for an upcoming `Workshop` hosted by `AWSCC`.
2. **Inspect**: Open the event details page and verify the date (Philippine time), venue, and remaining seat count.
3. **Register**: Sign in as a student (or create a new student account via `/Auth/Register`), register for the workshop, and confirm seats left decreased by 1.
4. **Duplicate check**: Attempt to register for the same workshop again and confirm a clear message is shown without an error page.
5. **Schedule & QR**: Locate the registered workshop in `/Schedule` (or `/Registrations/Mine`) and display the event attendance QR ticket (`/Attendance/Ticket/{registrationId}`).

Record completion time, friction points, and any failed steps inside this document (or as GitHub issues when engineering triage is needed) with redacted lines from `logs/cciscovery-YYYYMMDD.log`.

---

## Automated suite breakdown & verification commands

The NUnit 4 suite in [`tests/CCIScovery.Tests/`](../tests/CCIScovery.Tests/README.md) contains **311 tests**:
- **Unit (`62` tests across 7 files):** `AttendanceWindowTests`, `BlobUploadStoreTests`, `EventCapacityCalculatorTests`, `LiveUpdateTrackerTests`, `ModelAndHelperTests`, `PhilippineTimeTests`, `ScheduleConflictDetectorTests`.
- **Integration (`249` tests across 18 files):** `AdminTests`, `AttendanceTests`, `AuthAndRbacTests`, `BookmarksTests`, `CloudReadinessTests`, `DatabaseConstraintsTests`, `DemoSeederTests`, `EventDiscoveryTests`, `EventLifecycleIntegrationTests`, `HealthEndpointTests`, `InfoPagesTests`, `LiveUpdatesTests`, `OrganizationRegistrationAndFeedTests`, `OrganizationsTests`, `PosterUploadTests`, `ProfileTests`, `RegistrationsTests`, `SecurityAndRemediationTests`.

> **Real-device scanner QA pending:** NUnit verifies the rendered scanner markup, check-in state transitions, manual close/reopen, token handling, and role isolation, but not browser camera permissions, multi-camera switching, HTTPS tunnel behavior on physical phones/tablets, or touch ergonomics. Perform manual HTTPS camera QA on real phone/tablet/laptop browsers before marking the camera scanner device-verified.

Run all 5 standing checks before marking any QA or polish task ready for review:

```powershell
dotnet csharpier format .
dotnet csharpier check .
dotnet build CCIScovery.sln --configuration Release /warnaserror
dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
node scripts/verify-docs.mjs
```
