# QA Test Plan

> **At a Glance — Automated & Manual QA Status**
>
> | Area | Coverage & Status | Owner / Reference |
> | --- | --- | --- |
> | **Automated NUnit 4 Suite** | **270 tests total** (`50` Unit across 6 files + `220` Integration across 17 files) | [`tests/CCIScovery.Tests/README.md`](../tests/CCIScovery.Tests/README.md) |
> | **Manual QA Verification (`QA-CH1`)** | Criteria for Finals walkthrough across Student, Organization, and Administrator flows | Charlotte Almieda (Active) |
> | **Student Usability Testing (`QA-CH2`)** | 5+ CCIS student participants completing the end-to-end journey on seeded LocalDB | Charlotte Almieda (Active, Dec 9 – 12) |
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

This test plan tracks the **Criteria for Finals** from the CCIScovery project brief and divides verification between automated **NUnit 4** suites (Arrange-Act-Assert) and manual QA/usability checks led by **Charlotte Almieda** (QA Tester).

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
| **QR attendance** | Valid check-in token records `Present` and timestamp; duplicate scans report already checked in; wrong-event, closed-event, or cancelled tokens fail | `AttendanceTests` | Automated (NUnit 4); manual QA (`QA-CH1`) |
| **Approval workflow** | Organization self-registers `Pending` and sees the Pending Administrator Approval screen on `/Organizations/Manage`; Admin verifies (unlocking the full organizer workspace and public org feed) or rejects (`Suspended`); Organizer creates `Draft` and submits `PendingApproval`; Admin approves to `Approved` or returns (`Rejected`) | `OrganizationsTests`, `AdminTests`, `EventLifecycleIntegrationTests`, `OrganizationRegistrationAndFeedTests` | Automated (NUnit 4); manual QA (`QA-CH1`) |
| **Realtime notifications & live sync** | SSE `/live/stream` pushes live version changes across roles; `/live/notifications` rejects anonymous access and delivers role-scoped, PII-free notifications for Admin, Organization, and Student | `LiveUpdatesTests`, `LiveUpdateTrackerTests` | Automated (NUnit 4) |
| **Runtime uploads & cloud readiness** | Event posters, organization logos, and student photos validate magic bytes/size, persist via `BlobUploadStore` in Azure Blob Storage (with automatic local disk fallback when unset), and pass cloud startup/configuration checks | `BlobUploadStoreTests`, `PosterUploadTests`, `ProfileTests`, `CloudReadinessTests` | Automated (NUnit 4) |
| **Usability (`QA-CH2`)** | At least 5 student participants complete the end-to-end student journey without facilitator help | Manual protocol below | Active (`QA-CH2`, Dec 9 – 12) |

---

## Student usability test protocol (`QA-CH2`)

Run with at least 5 CCIS student testers on a clean seeded LocalDB instance (`http://localhost:5233`):

1. **Discover**: Open `/` (or `/Events`) and filter for an upcoming `Workshop` hosted by `AWSCC`.
2. **Inspect**: Open the event details page and verify the date (Philippine time), venue, and remaining seat count.
3. **Register**: Sign in as a student (or create a new student account via `/Auth/Register`), register for the workshop, and confirm seats left decreased by 1.
4. **Duplicate check**: Attempt to register for the same workshop again and confirm a clear message is shown without an error page.
5. **Schedule & QR**: Locate the registered workshop in `/Schedule` (or `/Registrations/Mine`) and display the event attendance QR ticket (`/Attendance/Ticket/{registrationId}`).

Record completion time, friction points, and any failed steps as GitHub issues using [`.github/ISSUE_TEMPLATE/bug_report.yml`](../.github/ISSUE_TEMPLATE/bug_report.yml) with redacted lines from `logs/cciscovery-YYYYMMDD.log`.

---

## Automated suite breakdown & verification commands

The NUnit 4 suite in [`tests/CCIScovery.Tests/`](../tests/CCIScovery.Tests/README.md) contains **270 tests**:
- **Unit (`50` tests across 6 files):** `BlobUploadStoreTests`, `EventCapacityCalculatorTests`, `LiveUpdateTrackerTests`, `ModelAndHelperTests`, `PhilippineTimeTests`, `ScheduleConflictDetectorTests`.
- **Integration (`220` tests across 17 files):** `AdminTests`, `AttendanceTests`, `AuthAndRbacTests`, `BookmarksTests`, `CloudReadinessTests`, `DatabaseConstraintsTests`, `EventDiscoveryTests`, `EventLifecycleIntegrationTests`, `HealthEndpointTests`, `InfoPagesTests`, `LiveUpdatesTests`, `OrganizationRegistrationAndFeedTests`, `OrganizationsTests`, `PosterUploadTests`, `ProfileTests`, `RegistrationsTests`, `SecurityAndRemediationTests`.

Run all 5 standing checks before marking any QA or polish task ready for review:

```powershell
dotnet csharpier format .
dotnet csharpier check .
dotnet build CCIScovery.sln --configuration Release /warnaserror
dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
node scripts/verify-docs.mjs
```
