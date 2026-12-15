# QA Test Plan

This test plan tracks the **Criteria for Finals** from the CCIScovery project brief and divides verification between automated xUnit suites and manual usability checks led by Charlotte (QA Tester).

## Criteria for Finals verification matrix

| Criterion | Expected behavior | Automated coverage | Status |
| --- | --- | --- | --- |
| **Event discovery** | Students locate approved events using search, organization, category, type, and date filters; unapproved events never appear | `EventDiscoveryTests`, `InfoPagesTests` | Automated & passing |
| **Seat availability** | Event cards and details show live remaining seats (`Capacity - Confirmed`) and close registration when full or past deadline | `EventCapacityCalculatorTests`, `PhilippineTimeTests`, `ModelAndHelperTests`, `EventDiscoveryTests` | Automated & passing |
| **Duplicate prevention** | A student cannot register for or bookmark the same event twice; check-in tokens are globally unique | `DatabaseConstraintsTests`, `RegistrationsTests`, `BookmarksTests` | Automated & passing; manual QA active (`QA-CH1`) |
| **Access control (RBAC)** | Anonymous users redirect to `/Auth/Login`; `Student` receives `403` on `/Admin` and `/Organizations/Manage`; `Organization` cannot access `/Admin`; public registration cannot escalate roles | `AuthAndRbacTests`, `SecurityAndRemediationTests`, `OrganizationRegistrationAndFeedTests` | Automated & passing; manual QA active (`QA-CH1`) |
| **Security baseline** | Antiforgery enforced on POST forms, open redirects blocked on login, `https://` validated on venue map links, security headers present | `AuthAndRbacTests`, `HealthEndpointTests`, `SecurityAndRemediationTests` | Automated & passing; manual QA active (`QA-CH1`) |
| **Registration lifecycle** | Registering decrements seats left; cancelling frees a seat; students cannot cancel others' registrations | `RegistrationsTests`, `EventLifecycleIntegrationTests` | Automated & passing; manual QA active (`QA-CH1`) |
| **Bookmarks & schedule** | Students toggle bookmarks on approved events and see overlap conflict warnings on `/Schedule` | `BookmarksTests`, `ScheduleConflictDetectorTests` | Automated & passing; manual QA active (`QA-CH1`) |
| **QR attendance** | Valid check-in token records `Present` and timestamp; duplicate scans report already checked in; wrong-event or cancelled tokens fail | `AttendanceTests` | Automated & passing; manual QA active (`QA-CH1`) |
| **Approval workflow** | Organization self-registers `Pending` and sees the Pending Administrator Approval screen on `/Organizations/Manage`, Admin verifies (unlocking the full organizer workspace and public org feed) or rejects, Organizer creates `Draft` and submits `PendingApproval`, Admin approves to `Approved`, event becomes publicly visible | `OrganizationsTests`, `AdminTests`, `EventLifecycleIntegrationTests`, `OrganizationRegistrationAndFeedTests` | Automated & passing; manual QA active (`QA-CH1`) |
| **Realtime notifications & live sync** | SSE `/live/stream` pushes live version changes across roles; `/live/notifications` rejects anonymous access and delivers role-scoped, PII-free notifications for Admin, Organization, and Student | `LiveUpdatesTests`, `LiveUpdateTrackerTests` | Automated & passing |
| **Runtime uploads & cloud readiness** | Event posters, organization logos, and student photos validate magic bytes/size, persist via `BlobUploadStore` in Azure Blob Storage (with automatic local disk fallback when unset), and pass cloud startup/configuration checks | `BlobUploadStoreTests`, `PosterUploadTests`, `ProfileTests`, `CloudReadinessTests` | Automated & passing |
| **Usability** | Test participants complete the end-to-end student journey without facilitator help | Manual script below | Active (`QA-CH2`, Dec 9 – 12) |

## Student usability test protocol

Run with at least 5 CCIS student testers on a clean seeded LocalDB instance:

1. **Discover**: Open `/` and filter for an upcoming `Workshop` hosted by `AWSCC`.
2. **Inspect**: Open the event details page and verify the date, venue, and remaining seat count.
3. **Register**: Sign in as a student (or create a new student account), register for the workshop, and confirm seats left decreased by 1.
4. **Duplicate check**: Attempt to register for the same workshop again and confirm a clear message is shown without an error page.
5. **Schedule & QR**: Locate the registered workshop in the personal schedule and display the event attendance QR ticket.

Record completion time, friction points, and any failed steps as GitHub issues using `.github/ISSUE_TEMPLATE/bug_report.yml` with redacted lines from `logs/cciscovery-YYYYMMDD.log`.

## Running the automated suite

```powershell
dotnet csharpier check .
dotnet build CCIScovery.sln --configuration Release /warnaserror
dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
```
