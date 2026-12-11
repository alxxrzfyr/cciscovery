# QA Test Plan

This test plan tracks the **Criteria for Finals** from the CCIScovery project brief and divides verification between automated xUnit suites and manual usability checks led by Charlotte (QA Tester).

## Criteria for Finals verification matrix

| Criterion | Expected behavior | Automated coverage | Status |
| --- | --- | --- | --- |
| **Event discovery** | Students locate approved events using search, organization, category, type, and date filters; unapproved events never appear | `EventDiscoveryTests` (10 integration tests) | Automated & passing |
| **Seat availability** | Event cards and details show live remaining seats (`Capacity - Confirmed`) and close registration when full or past deadline | `EventCapacityCalculatorTests`, `EventDiscoveryTests` | Automated & passing |
| **Duplicate prevention** | A student cannot register for or bookmark the same event twice; check-in tokens are globally unique | `DatabaseConstraintsTests` (real SQL `UNIQUE` constraints) | Constraint passing; registration UI pending `Registrations` feature |
| **Access control (RBAC)** | Anonymous users redirect to `/Auth/Login`; `Student` receives `403` on `/Admin` and `/Organizations/Manage`; `Organization` cannot access `/Admin`; public registration cannot escalate roles | `AuthAndRbacTests` (13 integration tests) | Automated & passing |
| **Security baseline** | Antiforgery enforced on POST forms, open redirects blocked on login, `https://` validated on venue map links, security headers present | `AuthAndRbacTests`, `HealthEndpointTests` | Automated & passing |
| **Registration lifecycle** | Registering decrements seats left; cancelling frees a seat; students cannot cancel others' registrations | Planned in `RegistrationsTests` | Pending `Registrations` feature |
| **QR attendance** | Valid check-in token records `Present` and timestamp; duplicate scans report already checked in; wrong-event or cancelled tokens fail | Planned in `AttendanceTests` | Pending `Attendance` feature |
| **Approval workflow** | Organizer creates `Draft`, submits `PendingApproval`, Admin approves to `Approved`, event becomes publicly visible | Planned in `AdminApprovalTests` | Pending `Organizations` & `Admin` features |
| **Usability** | Test participants complete the end-to-end student journey without facilitator help | Manual script below | Scheduled for Dec 9 – 12 |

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
