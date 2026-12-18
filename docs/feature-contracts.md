# Feature Contracts

> **At a Glance — Route, Policy & TempData Cheat Sheet**
>
> **Auth Policies (`AppPolicies`):**
> - **Public (`[AllowAnonymous]`):** `/`, `/Events`, `/Events/Details/{id}`, `/Organizations/{id}`, `/Organizations/{id}/Logo`, `/Auth/Login`, `/Auth/Register`, `/Auth/RegisterOrganization`, `/Auth/AccessDenied`, `/Info/*`, `/sitemap.xml`, `/live/version`, `/live/stream`, `/health`, `/uploads/posters/{fileName}`, `/Error/*`
> - **`AppPolicies.RequireStudent` (`Student`):** `/Registrations/*`, `/Bookmarks/*`, `/Schedule`, `/Attendance/Ticket/{registrationId}`, `/Profile`, `/Profile/Photo`, `/Profile/Logos/{id}`
> - **`AppPolicies.RequireOrganization` (`Organization`):** `/Organizations/Manage`, `/Organizations/Events/*`, `/Organizations/Profile`, `/Organizations/Logo`, `/Attendance/Scan/{eventId}`, `/Attendance/CheckIn`
> - **`AppPolicies.RequireAdministrator` (`Administrator`):** `/Admin`, `/Admin/Events/*`, `/Admin/Organizations`, `/Admin/Organizations/*`, `/Admin/Users`, `/Admin/Users/SetRole`
> - **Any Authenticated (`[Authorize]`):** `/Auth/Logout`, `/live/notifications`
>
> **Standard `TempData` Flash Keys (`Views/Shared/_FlashToasts.cshtml` via `_Layout.cshtml`):**
> - `TempData["SuccessMessage"]` — completed mutations (auto-dismiss 6s toast)
> - `TempData["ErrorMessage"]` — rejected transitions, capacity/race failures, validation/guard errors (sticky alert)
> - `TempData["InfoMessage"]` — idempotent/informational notices (auto-dismiss 6s toast)
>
> **Antiforgery & Security Rule:** Every `POST` action MUST enforce `[ValidateAntiForgeryToken]`, re-verify record ownership on mutations, and guard redirects with `Url.IsLocalUrl(...)`. All core slices are **live on `dev`**—preserve every `@model`, route, `asp-action`, `asp-for`/`name`, and `TempData` key below.

---

This document is the authoritative **Live Contract Reference** for `src/CCIScovery.Web/`. See [`roadmap.md`](roadmap.md), [`mvc-development-guide.md`](mvc-development-guide.md), [`frontend-ui-guide.md`](frontend-ui-guide.md), and [ADR 0004](decisions/0004-standard-mvc-folder-structure.md).

## Contract boundary & 2-stage handoff rules

1. **Stage 1 (Backend — Complete on `dev`):** Owns `sealed` Controllers, `sealed` ViewModels, pure Helpers, and NUnit tests.
2. **Stage 2 (Frontend UI — Complete on `dev`):** Owns Razor views in `Views/` and assets in `wwwroot/`.
3. **Post-Implementation Polish Guardrail:** Any polishment or bug fix on `dev` MUST preserve every `@model`, route, `asp-action`, `asp-for`/`name`, `TempData` key, and antiforgery binding below so the NUnit 4 suite stays green.

---

## Feature & Endpoint Inventory

| Feature | Entry routes | Policy | `@model` / Payload | Primary files |
| --- | --- | --- | --- | --- |
| `Events` | `GET /`, `GET /Events`, `GET /Events/Details/{id:int}` | `[AllowAnonymous]` (Admin/Org receive `403` on `/Events*`; `/` redirects to workspace) | `EventListViewModel`, `EventDetailViewModel` | `Controllers/EventsController.cs`, `Models/ViewModels/EventViewModels.cs`, `Views/Events/` |
| `Auth` | `GET/POST /Auth/Login`, `GET/POST /Auth/Register`, `GET/POST /Auth/RegisterOrganization`, `POST /Auth/Logout`, `GET /Auth/AccessDenied` | `[AllowAnonymous]` (`Logout` requires `[Authorize]`) | `LoginViewModel`, `RegisterViewModel`, `RegisterOrganizationViewModel` | `Controllers/AuthController.cs`, `Models/ViewModels/AuthViewModels.cs`, `Views/Auth/` |
| `Registrations` | `GET /Registrations/Mine`, `POST /Registrations/Create`, `POST /Registrations/Cancel/{id:int}` | `RequireStudent` | `MyRegistrationsViewModel` | `Controllers/RegistrationsController.cs`, `Models/ViewModels/RegistrationViewModels.cs`, `Views/Registrations/Mine.cshtml` |
| `Bookmarks` | `GET /Bookmarks/Mine`, `GET /Schedule`, `POST /Bookmarks/Toggle` | `RequireStudent` | `MyBookmarksViewModel`, `PersonalScheduleViewModel` | `Controllers/BookmarksController.cs`, `Models/ViewModels/BookmarkViewModels.cs`, `Helpers/ScheduleConflictDetector.cs`, `Views/Bookmarks/` |
| `Attendance` | `GET /Attendance/Ticket/{registrationId:int}`, `GET /Attendance/Scan/{eventId:int}`, `POST /Attendance/CheckIn` | `RequireStudent` (`Ticket`), `RequireOrganization` (`Scan`, `CheckIn`) | `AttendanceTicketViewModel`, `AttendanceScanViewModel` | `Controllers/AttendanceController.cs`, `Models/ViewModels/AttendanceViewModels.cs`, `Views/Attendance/` |
| `Profile` | `GET/POST /Profile`, `GET/POST /Profile/Photo`, `GET /Profile/Logos/{id:int}` | `RequireStudent` | `StudentProfileInputModel`, binary image stream (`ETag`/304) | `Controllers/ProfileController.cs`, `Models/ViewModels/StudentProfileInputModel.cs`, `Helpers/ProfileImages.cs`, `Views/Profile/Index.cshtml` |
| `Organizations` | `GET /Organizations/{id:int}`, `GET /Organizations/{id:int}/Logo`, `GET /Organizations/Manage`, `GET/POST /Organizations/Events/Create`, `GET/POST /Organizations/Events/Edit/{id:int}`, `POST /Organizations/Events/Submit/{id:int}`, `POST /Organizations/Events/Delete/{id:int}`, `GET /Organizations/Events/Participants/{id:int}`, `GET/POST /Organizations/Profile`, `GET/POST /Organizations/Logo` | `[AllowAnonymous]` (`Show`, `PublicLogo`), `RequireOrganization` (all management routes) | `OrganizationPublicProfileViewModel`, `OrganizerWorkspaceViewModel`, `OrganizationEventInputModel`, `EventParticipantsViewModel`, `OrganizationProfileInputModel` | `Controllers/OrganizationsController.cs`, `Models/ViewModels/OrganizationViewModels.cs`, `Models/ViewModels/OrganizerWorkspaceViewModel.cs`, `Views/Organizations/` |
| `Admin` | `GET /Admin`, `GET /Admin/Events/Pending`, `GET /Admin/Events/Approved`, `GET /Admin/Events/Details/{id:int}`, `POST /Admin/Events/Approve/{id:int}`, `POST /Admin/Events/Return/{id:int}`, `GET /Admin/Organizations`, `POST /Admin/Organizations/Verify/{id:int}`, `POST /Admin/Organizations/Reject/{id:int}`, `POST /Admin/Organizations/Restore/{id:int}`, `GET /Admin/Users`, `POST /Admin/Users/SetRole` | `RequireAdministrator` | `AdminDashboardViewModel`, `AdminPendingEventsViewModel`, `AdminApprovedEventsViewModel`, `AdminEventDetailsViewModel`, `AdminOrganizationsViewModel`, `AdminUsersViewModel` | `Controllers/AdminController.cs`, `Models/ViewModels/AdminViewModels.cs`, `Models/ViewModels/AdminDashboardViewModel.cs`, `Views/Admin/` |
| `Live Updates` | `GET /live/version`, `GET /live/stream`, `GET /live/notifications` | `[AllowAnonymous]` (`version`, `stream`), `[Authorize]` (`notifications`) | JSON / SSE `text/event-stream` | `Controllers/LiveController.cs`, `Helpers/LiveUpdateTracker.cs`, `Views/Shared/_Layout.cshtml`, `wwwroot/js/site.js` |
| `Info & Ops` | `GET /Info/Privacy`, `GET /Info/Terms`, `GET /Info/Faq`, `GET /Info/Accessibility`, `GET /sitemap.xml`, `GET /health`, `GET/HEAD /uploads/posters/{fileName}`, `GET /Error`, `GET /Error/{statusCode:int}` | `[AllowAnonymous]` | `ErrorViewModel` (`Error.cshtml`, `RateLimited.cshtml`), XML, JSON, image stream | `Controllers/InfoController.cs`, `Controllers/ErrorController.cs`, `Helpers/PosterStorage.cs`, `Helpers/HealthResponseWriter.cs`, `Views/Info/`, `Views/Shared/` |

---

## Shared & Events Contracts (`FE-A1`, `FE-A2`, `BE-L2`)

- **Shared Flash Alerts (`FE-A1`):** `Views/Shared/_Layout.cshtml` renders `Views/Shared/_FlashToasts.cshtml`, surfacing dismissible toasts whenever `TempData["SuccessMessage"]`, `TempData["ErrorMessage"]`, or `TempData["InfoMessage"]` is non-empty.
- **Discovery & Details (`EventsController`):**
  - `GET /` and `GET /Events` (`asp-action="Index"`): binds `[FromQuery] EventSearchCriteria` (`Search`, `OrganizationId`, `Category`, `EventType`, `DateFrom`, `DateTo`, `Page`). Returns `View` with `@model CCIScovery.Web.Models.ViewModels.EventListViewModel` (including `DateRangeError` when `DateFrom > DateTo`). Only `EventStatus.Approved` events from non-suspended organizations with `EndDateUtc >= nowUtc` appear (`PageSize = 12`). Authenticated `Administrator` or `Organization` users on `/` are redirected to their workspaces (and receive `403` on direct `/Events*` requests); signed-in `Student` users requesting `/` without a query string redirect to `/Events`.
  - `GET /Events/Details/{id:int}` (`asp-action="Details"`): returns `NotFound()` unless `Status == EventStatus.Approved` and `Organization.Status != OrganizationStatus.Suspended`. Returns `View` with `@model CCIScovery.Web.Models.ViewModels.EventDetailViewModel`:
    - `IsRegistered` (`RegistrationStatus.Confirmed`), `CurrentRegistrationId`, `CurrentRegistrationAttendanceStatus`, `CanCancelRegistration` (`isRegistered && attendance != Present && EndDateUtc > nowUtc`), `IsBookmarked`, `RegistrationOpen`, `RemainingSeats`.
    - `OrganizationId` is populated only when `Organization.Status == OrganizationStatus.Verified` (links to `GET /Organizations/{id}`); otherwise `0`.

---

## Auth (`FE-A3`)

- **Routes & HTTP Methods (`AuthController`):**
  - `GET /Auth/Login` & `POST /Auth/Login` (`asp-action="Login"`, `[ValidateAntiForgeryToken]`, `[EnableRateLimiting("auth-login")]`, `@model LoginViewModel`: `Email`, `Password`, `RememberMe`, `ReturnUrl`) — unified login for `Student`, `Organization`, and `Administrator`.
  - `GET /Auth/Register` & `POST /Auth/Register` (`asp-action="Register"`, `[ValidateAntiForgeryToken]`, `[EnableRateLimiting("auth-register")]`, `@model RegisterViewModel`: `FullName`, `Email`, `StudentNumber`, `Password`, `ConfirmPassword`, `AcceptTerms`, `ReturnUrl`) — public **Student-only** self-registration (always assigns `AppRoles.Student`).
  - `GET /Auth/RegisterOrganization` & `POST /Auth/RegisterOrganization` (`asp-action="RegisterOrganization"`, `multipart/form-data`, `[ValidateAntiForgeryToken]`, `[EnableRateLimiting("auth-register")]`, `@model RegisterOrganizationViewModel`) — public **Organization** self-registration.
  - `POST /Auth/Logout` (`[Authorize]`, `asp-action="Logout"`, `[ValidateAntiForgeryToken]`) — rotates `SecurityStamp`, marks revocation in `RoleRevocationTracker`, signs out, and `LocalRedirect("/")`.
  - `GET /Auth/AccessDenied` (`asp-action="AccessDenied"`) — sets HTTP `403`.
- **Organization Registration Input & Rules (`RegisterOrganizationViewModel`):**
  - Inputs (`asp-for`): `OrganizationName`, `ShortCode` (normalized uppercase and unique), `Bio`, optional `LogoFile` (validated via `PosterStorage.ValidateAsync`, PNG/JPG/WebP up to 5 MB), `Email`, `Password`, `ConfirmPassword`, `AcceptTerms`, optional `ReturnUrl`.
  - Atomically creates an `OrganizationStatus.Pending` `Organization` and an `ApplicationUser` (`OrganizationId = org.OrganizationId`) in `AppRoles.Organization`, rolling back cleanly on duplicate email/short code or Identity failure.
  - Saves optional logo via `ProfileImages.Organization(org.OrganizationId)`, signs the organization account in, notifies Admin and Organization workspaces, logs IDs via `[LoggerMessage]`, sets `TempData["InfoMessage"]`, and redirects to `/Organizations/Manage` (or validated role-allowed local `ReturnUrl`).

---

## Registrations (`BE-L1`, `BE-L2`, `FE-A4`)

**Backend Owner:** Levy Delos Reyes (`BE-L1`, `BE-L2`). **Frontend Owner:** Alex Berin (`FE-A4`). **Status:** Live (merged to `dev`).

- **Routes & HTTP Methods (`RegistrationsController`):**
  - `POST /Registrations/Create` (`asp-action="Create"`, `BE-L1`)
  - `POST /Registrations/Cancel/{id:int}` (`asp-action="Cancel"`, `BE-L1`)
  - `GET /Registrations/Mine` (`asp-action="Mine"`, optional `page`, `BE-L2`, `@model MyRegistrationsViewModel`)
- **Policy:** `[Authorize(Policy = AppPolicies.RequireStudent)]`. All `POST` actions use `[ValidateAntiForgeryToken]` and `[EnableRateLimiting("registration-write")]`.
- **POST Form Input Names (`Views/Events/Details.cshtml`, `Views/Registrations/Mine.cshtml`):**
  - `Create`: `eventId` (`int eventId`), optional `returnUrl` (`string? returnUrl`, guarded with `Url.IsLocalUrl`)
  - `Cancel`: route `id` (`int id`), optional `returnUrl` (`string? returnUrl`, guarded with `Url.IsLocalUrl`)
- **ViewModel Contract (`src/CCIScovery.Web/Models/ViewModels/RegistrationViewModels.cs`):**
  - `public sealed record StudentRegistrationItemViewModel(int RegistrationId, int EventId, string EventTitle, string OrganizationShortCode, DateTime StartDateUtc, DateTime EndDateUtc, string Venue, RegistrationStatus Status, AttendanceStatus AttendanceStatus, string? PosterPath = null);`
  - `public sealed class MyRegistrationsViewModel { public required IReadOnlyList<StudentRegistrationItemViewModel> Registrations { get; init; } }`
- **TempData Keys & Redirects:**
  - `Create` redirects to `Events/Details/{eventId}` (or validated local `returnUrl`) with `TempData["SuccessMessage"] = "Registration confirmed."` or `TempData["ErrorMessage"]` when closed/full/duplicate.
  - `Cancel` redirects to `Registrations/Mine` (or validated local `returnUrl`) with `TempData["SuccessMessage"] = "Registration cancelled."` or `TempData["ErrorMessage"]` (already cancelled, already checked in as `Present`, or event ended).
- **Rules:**
  1. Event exists with `Status == EventStatus.Approved` and `Organization.Status != OrganizationStatus.Suspended` (otherwise `NotFound()`).
  2. `EventCapacityCalculator.IsRegistrationOpen(...)` is true (`nowUtc <= RegistrationDeadlineUtc` and `Confirmed < Capacity`).
  3. On SQL Server, locks the target `Events` row (`WITH (UPDLOCK, HOLDLOCK)`); if the student has a `Cancelled` row for `(UserId, EventId)`, flips `Status` back to `Confirmed`, resets `AttendanceStatus = Pending`, `CheckedInAtUtc = null`, and sets `CheckInToken = RandomNumberGenerator.GetHexString(32)`.
  4. Catches `DbUpdateException` on last-seat/concurrency races and surfaces `TempData["ErrorMessage"]` cleanly.
  5. `Cancel` verifies `registration.UserId == currentUserId` (otherwise `NotFound()`).

---

## Bookmarks & Personal Schedule (`BE-L3`, `BE-L4`, `FE-A4`)

**Backend Owner:** Levy Delos Reyes (`BE-L3`, `BE-L4`). **Frontend Owner:** Alex Berin (`FE-A4`). **Status:** Live (merged to `dev`).

- **Routes & HTTP Methods (`BookmarksController`):**
  - `POST /Bookmarks/Toggle` (`asp-action="Toggle"`, `[EnableRateLimiting("registration-write")]`, `BE-L3`)
  - `GET /Bookmarks/Mine` (`asp-action="Mine"`, `[FromQuery] int page`, `@model MyBookmarksViewModel`, `BE-L3`)
  - `GET /Schedule` (`[HttpGet("/Schedule")]`, `asp-action="Schedule"`, `[FromQuery] int page`, `@model PersonalScheduleViewModel`, `BE-L4`)
- **Policy:** `[Authorize(Policy = AppPolicies.RequireStudent)]`. All `POST` actions use `[ValidateAntiForgeryToken]`.
- **POST Form Input Names (`Views/Events/Details.cshtml`, `Views/Events/_EventCardActions.cshtml`, `Views/Bookmarks/Mine.cshtml`):**
  - `Toggle`: `eventId` (`int eventId`), optional `returnUrl` (`string? returnUrl`, guarded with `Url.IsLocalUrl`)
- **ViewModel & Helper Contracts (`src/CCIScovery.Web/Models/ViewModels/BookmarkViewModels.cs`, `src/CCIScovery.Web/Helpers/ScheduleConflictDetector.cs`):**
  - `public sealed record BookmarkedEventItemViewModel(int EventId, string Title, string OrganizationShortCode, EventCategory Category, DateTime StartDateUtc, DateTime EndDateUtc, string Venue, int Capacity, int ConfirmedRegistrations, DateTime SavedAtUtc, string? PosterPath = null, DateTime RegistrationDeadlineUtc = default);`
  - `public sealed class MyBookmarksViewModel { public required IReadOnlyList<BookmarkedEventItemViewModel> Bookmarks { get; init; } }`
  - `public sealed record ScheduleItemViewModel(int EventId, string Title, string OrganizationShortCode, DateTime StartDateUtc, DateTime EndDateUtc, string Venue, bool IsRegistered, bool IsBookmarked, bool HasConflict, IReadOnlyList<string> ConflictingEventTitles, string? PosterPath = null);`
  - `public sealed class PersonalScheduleViewModel { public required IReadOnlyList<ScheduleItemViewModel> Items { get; init; } }`
  - `ScheduleConflictDetector` (pure `public static class` in `Helpers/`): detects overlapping intervals (`a.StartDateUtc < b.EndDateUtc && b.StartDateUtc < a.EndDateUtc`) across distinct events (adjacent `end == start` does not conflict).
- **TempData Keys & Redirects:**
  - `Toggle`: `TempData["SuccessMessage"]` (`"Event bookmarked."` / `"Bookmark removed."`), `TempData["InfoMessage"]` on concurrent toggle, or `TempData["ErrorMessage"]` (`"Past events cannot be bookmarked."`); redirects to validated local `returnUrl` or `Bookmarks/Mine`.

---

## Attendance (`BE-L5`, `FE-A6`)

**Backend Owner:** Levy Delos Reyes (`BE-L5`). **QA:** Charlotte Almieda. **Frontend Owner:** Alex Berin (`FE-A6`). **Status:** Live (merged to `dev`).

- **Routes & HTTP Methods (`AttendanceController`):**
  - `GET /Attendance/Ticket/{registrationId:int}` (`asp-action="Ticket"`, `[ResponseCache(NoStore = true)]`, `@model AttendanceTicketViewModel`)
  - `GET /Attendance/Scan/{eventId:int}` (`asp-action="Scan"`, `@model AttendanceScanViewModel`)
  - `POST /Attendance/CheckIn` (`asp-action="CheckIn"`, `[EnableRateLimiting("checkin")]`)
  - `POST /Attendance/CloseCheckIn` & `POST /Attendance/ReopenCheckIn` (`asp-action="CloseCheckIn"`/`"ReopenCheckIn"`, `[ValidateAntiForgeryToken]`, `[EnableRateLimiting("checkin")]`)
- **Policies:**
  - `Ticket`: `[Authorize(Policy = AppPolicies.RequireStudent)]` — requires `registration.UserId == currentUserId`, `Status == RegistrationStatus.Confirmed`, and `Event.Status == EventStatus.Approved` (otherwise `NotFound()`). Online events (`EventType.Online`) render the ticket with `SupportsCheckIn = false` and no QR/code; on-site and hybrid events render the QR and 6-character code.
  - `Scan`, `CheckIn`, `CloseCheckIn`, and `ReopenCheckIn`: `[Authorize(Policy = AppPolicies.RequireOrganization)]` with `[ValidateAntiForgeryToken]` on POST — requires `Event.Status == EventStatus.Approved`, `Organization.Status == OrganizationStatus.Verified`, organizer's `ApplicationUser.OrganizationId == Event.OrganizationId`, and an on-site or hybrid event (`EventType.Online` returns `NotFound()`). `CheckIn` also enforces the `AttendanceWindow` (`2 hours` before `StartDateUtc` through the scheduled `EndDateUtc` plus a `5 minute` post-end grace period). `Scan` always renders the scanner card, with disabled/notice state outside the window or when manually closed.
  - Manual close/reopen state is tracked in-memory per event (`CheckInControlTracker` singleton) because the locked 5-table schema has no override column; it resets when the app restarts. `ReopenCheckIn` and `CloseCheckIn` are only exposed on `Scan.cshtml` while the event is naturally within its check-in window.
- **POST Form Input Names (`Views/Attendance/Scan.cshtml`):**
  - `CheckIn`: `[FromForm] int eventId`, `[FromForm] string? token`
  - `CloseCheckIn` / `ReopenCheckIn`: `[FromForm] int eventId`
- **ViewModel Contract (`src/CCIScovery.Web/Models/ViewModels/AttendanceViewModels.cs`):**
  - `AttendanceTicketViewModel`: `RegistrationId`, `EventId`, `EventTitle`, `OrganizationShortCode`, `StartDateUtc`, `Venue`, `CheckInToken`, `AttendanceStatus`, `QrSvgOrDataUri` (in-process Version 4-L SVG data URI encoding `CheckInToken` only—zero external packages or PII), `SupportsCheckIn` (`false` for online events).
  - `AttendanceScanViewModel`: `EventId`, `EventTitle`, `ConfirmedCount`, `PresentCount`, `StartDateUtc`, `CheckInOpensUtc`, `EndDateUtc`, `IsCheckInNotYetOpen`, `IsCheckInClosed`, `IsCheckInManuallyClosed`, `Token`.
- **TempData Keys & Redirects:**
  - `CheckIn` redirects to `Attendance/Scan/{eventId}` with `TempData["SuccessMessage"] = "Attendance recorded."`, `TempData["InfoMessage"] = "This registration is already checked in."` or `"This registration is already checked in at h:mm tt PHT."`, or `TempData["ErrorMessage"]` (invalid/wrong-event/cancelled token, before 2-hour pre-start window, after the post-end grace period, or manually closed). `CloseCheckIn`/`ReopenCheckIn` redirect to `Attendance/Scan/{eventId}` with `TempData["InfoMessage"]`.
  - JSON `CheckIn` responses mirror those states, include a `reason` (`invalid`, `wrong-event`, `cancelled`, `unknown`, `window-closed`, `window-not-open`, `manually-closed`) for rejected scans, and include `checkedInAtLabel` (Philippine time) for duplicate scans so the scanner can show when the attendee was first checked in.

---

## Student Profile (`ProfileController`)

- **Routes & HTTP Methods (`ProfileController`, `[Authorize(Policy = AppPolicies.RequireStudent)]`):**
  - `GET /Profile` (`asp-action="Index"`, `@model StudentProfileInputModel`: `FullName`, `StudentNumber`, `ProgramCode`, read-only `Email`, `StudentId`)
  - `POST /Profile` (`asp-action="Index"`, `[ValidateAntiForgeryToken]`, sets `TempData["SuccessMessage"] = "Student profile updated."`)
  - `GET /Profile/Photo` (`asp-action="Photo"`, `[AllowPrivateRevalidation]`, returns `ETag`/`304` or `404`)
  - `POST /Profile/Photo` (`asp-action="Photo"`, `[ValidateAntiForgeryToken]`, `[EnableRateLimiting("profile-image")]`, `multipart/form-data`, inputs: `IFormFile? image`, `bool remove`; sets `TempData["SuccessMessage"]` / `TempData["ErrorMessage"]`)
  - `GET /Profile/Logos/{id:int}` (`asp-action="Logo"`, `[AllowPrivateRevalidation]`, returns logo for verified organization or `404`)

---

## Organizations (`BE-C1`, `BE-C2`, `FE-A5`)

**Backend Owner:** Charles Galano (`BE-C1`, `BE-C2`). **Frontend Owner:** Alex Berin (`FE-A5`). **Status:** Live (merged to `dev`).

- **Routes & HTTP Methods (`OrganizationsController`):**
  - `GET /Organizations/{id:int}` (`Show`, `[AllowAnonymous]`, optional `scope`: `all`/`upcoming`/`past`, `page`, `@model OrganizationPublicProfileViewModel`)
  - `GET /Organizations/{id:int}/Logo` (`PublicLogo`, `[AllowAnonymous]`, `[AllowPrivateRevalidation]`)
  - `GET /Organizations/Manage` (`Manage`, `page`, `@model OrganizerWorkspaceViewModel`)
  - `GET /Organizations/Events/Create` & `POST /Organizations/Events/Create` (`CreateEvent`, `multipart/form-data`, `@model OrganizationEventInputModel`)
  - `GET /Organizations/Events/Edit/{id:int}` & `POST /Organizations/Events/Edit/{id:int}` (`EditEvent`, `multipart/form-data`, `@model OrganizationEventInputModel`)
  - `POST /Organizations/Events/Submit/{id:int}` (`SubmitEvent`, optional `page`)
  - `POST /Organizations/Events/Delete/{id:int}` (`DeleteEvent`, optional `page`)
  - `GET /Organizations/Events/Participants/{id:int}` (`Participants`, `page`, `@model EventParticipantsViewModel`)
  - `GET /Organizations/Profile` & `POST /Organizations/Profile` (`Profile`, `@model OrganizationProfileInputModel`)
  - `GET /Organizations/Logo` & `POST /Organizations/Logo` (`Logo`, `multipart/form-data`, inputs: `IFormFile? image`, `bool remove`, `[EnableRateLimiting("profile-image")]`)
- **Policy:** `[Authorize(Policy = AppPolicies.RequireOrganization)]` on management actions; `Show` and `PublicLogo` are `[AllowAnonymous]` and strictly require `OrganizationStatus.Verified` (`404 Not Found` otherwise). Every `POST` uses `[ValidateAntiForgeryToken]`, and every organizer query/mutation scopes to `ApplicationUser.OrganizationId`.
- **POST Form Input Names (`Views/Organizations/`):**
  - `CreateEvent` / `EditEvent` (`_EventFields.cshtml`): `Title`, `Description`, `Category`, `EventType`, `StartDateLocal`, `EndDateLocal`, `RegistrationDeadlineLocal`, `Venue`, `VenueMapUrl`, `Capacity`, optional `PosterFile` (PNG/JPG/WebP up to 5 MB), and on edit `RemovePoster` (`bool`). Philippine times (UTC+8) are converted to UTC via `PhilippineTime.TryToUtc`.
  - `SubmitEvent`: route `id` (`int id`), optional `page`.
  - `Profile`: `Name`, `ShortCode`, `Description`, `ContactEmail`.
  - `Logo` (`_ProfileImage.cshtml`): `image` (`IFormFile?`) or `remove` (`bool`).
- **ViewModel Contracts (`OrganizerWorkspaceViewModel.cs`, `OrganizationViewModels.cs`):**
  - `OrganizerEventRowViewModel(int EventId, string Title, EventStatus Status, DateTime StartDateUtc, int Capacity, int ConfirmedRegistrations)`
  - `OrganizerWorkspaceViewModel(string FullName, string? OrganizationName, OrganizationStatus? OrganizationStatus = null, IReadOnlyList<OrganizerEventRowViewModel>? Events = null, int Page = 1, int TotalPages = 1, int OrganizationId = 0, string? OrganizationShortCode = null, string? OrganizationDescription = null, string? ContactEmail = null, bool HasLogo = false, DateTime? OrganizationCreatedAtUtc = null)`
  - `OrganizationEventInputModel`: `EventId`, `Title`, `Description`, `Category`, `EventType`, `StartDateLocal`, `EndDateLocal`, `RegistrationDeadlineLocal`, `Venue`, `VenueMapUrl`, `Capacity`, `PosterFile`, `RemovePoster`, `ExistingPosterPath`, `EventStatus`
  - `EventParticipantRowViewModel(int RegistrationId, string FullName, string? StudentNumber, string? ProgramCode, AttendanceStatus AttendanceStatus, DateTime RegisteredAtUtc)`
  - `EventParticipantsViewModel(int EventId, string EventTitle, int Capacity, int ConfirmedCount, int RemainingSeats, IReadOnlyList<EventParticipantRowViewModel> Participants, int Page = 1, int TotalPages = 1, EventStatus EventStatus = EventStatus.Draft, OrganizationStatus OrganizationStatus = OrganizationStatus.Pending)`
  - `OrganizationProfileInputModel`: `OrganizationId`, `Name`, `ShortCode`, `Description`, `ContactEmail`, `Status`
  - `OrganizationPublicProfileViewModel`: `OrganizationId`, `Name`, `ShortCode`, `Description`, `ContactEmail`, `HasLogo`, `Events`, `Scope`, `AllCount`, `UpcomingCount`, `PastCount`, `Page`, `TotalPages`
- **TempData Keys & Workflow Rules:**
  - `Manage` adapts by `OrganizationStatus`: `Pending` displays the onboarding stepper; `Suspended` displays the suspended panel; `Verified` shows the full organizer workspace and public page link (`/Organizations/{id}`).
  - `CreateEvent` always creates `EventStatus.Draft`; `EditEvent` permits only `Draft` or `Rejected` events owned by `OrganizationId`. Never allows an organizer to set `Approved`.
  - `SubmitEvent`: transitions `Draft`/`Rejected` → `PendingApproval` only when `Organization.Status == OrganizationStatus.Verified` and `EndDateUtc > nowUtc` (clears `ReturnReason`).
  - `DeleteEvent`: deletes own `Draft`/`Rejected` event with zero registrations and cleans up its poster (`TempData["SuccessMessage"] = "Event deleted."`).
  - `TempData["SuccessMessage"]` on success (`"Draft event created."`, `"Draft event updated."` / `"Returned event updated."`, `"Event submitted for approval."`, `"Organization profile updated."`, `"Logo updated."` / `"Logo removed."`) or `TempData["ErrorMessage"]` on blocked/invalid state.

---

## Admin (`BE-C3`, `BE-C4`, `BE-C5`, `FE-A5`)

**Backend Owner:** Charles Galano (`BE-C3`, `BE-C4`, `BE-C5`). **Frontend Owner:** Alex Berin (`FE-A5`). **Status:** Live (merged to `dev`).

- **Routes & HTTP Methods (`AdminController`, `[Authorize(Policy = AppPolicies.RequireAdministrator)]`):**
  - `GET /Admin` (`Index`, `@model AdminDashboardViewModel`)
  - `GET /Admin/Events/Pending` (`PendingEvents`, `page`, `@model AdminPendingEventsViewModel`, `BE-C3`)
  - `GET /Admin/Events/Approved` (`ApprovedEvents`, `scope`: `all`/`upcoming`/`past`, `page`, `@model AdminApprovedEventsViewModel`)
  - `GET /Admin/Events/Details/{id:int}` (`EventDetails`, optional `returnScope`: `pending`/`all`/`upcoming`/`past`, `@model AdminEventDetailsViewModel`)
  - `POST /Admin/Events/Approve/{id:int}` (`Approve`, `[ValidateAntiForgeryToken]`, `BE-C3`)
  - `POST /Admin/Events/Return/{id:int}` (`Return`, `[ValidateAntiForgeryToken]`, `BE-C3`)
  - `GET /Admin/Organizations` (`Organizations`, `page`, `@model AdminOrganizationsViewModel`, `BE-C4`)
  - `POST /Admin/Organizations/Verify/{id:int}` (`Verify`, `[ValidateAntiForgeryToken]`, `BE-C4`)
  - `POST /Admin/Organizations/Reject/{id:int}` (`Reject`, `[ValidateAntiForgeryToken]`)
  - `POST /Admin/Organizations/Restore/{id:int}` (`Restore`, `[ValidateAntiForgeryToken]`)
  - `GET /Admin/Users` (`Users`, `page`, `@model AdminUsersViewModel`, `BE-C5`)
  - `POST /Admin/Users/SetRole` (`SetRole`, `[ValidateAntiForgeryToken]`, `BE-C5`)
- **POST Form Input Names (`Views/Admin/`):**
  - `Approve`: route `id` (`int id`), optional `page` (`int? page`)
  - `Return`: route `id` (`int id`), `reason` (`string? reason`, max 1000 chars), optional `page` (`int? page`)
  - `Verify` / `Reject`: route `id` (`int id`), optional `page` (`int? page`)
  - `SetRole`: `userId` (`int userId`), `role` (`string? role`), optional `organizationId` (`int? organizationId`), optional `page` (`int? page`)
- **ViewModel Contracts (`AdminDashboardViewModel.cs`, `AdminViewModels.cs`):**
  - `AdminDashboardViewModel(int Organizations, int PendingOrganizations, int PendingEvents, int ApprovedEvents, int Users)`
  - `PendingEventModerationItemViewModel(...)` + `AdminPendingEventsViewModel` (`Events`, `Page`, `TotalPages`)
  - `ApprovedEventItemViewModel(...)` + `AdminApprovedEventsViewModel` (`Events`, `Scope`, `AllCount`, `UpcomingCount`, `PastCount`, `Page`, `TotalPages`)
  - `AdminEventDetailsViewModel` (`EventId`, `Title`, `Description`, `OrganizationName`, `OrganizationShortCode`, `OrganizationStatus`, `Category`, `EventType`, `Status`, `StartDateUtc`, `EndDateUtc`, `RegistrationDeadlineUtc`, `Venue`, `VenueMapUrl`, `PosterPath`, `Capacity`, `ConfirmedRegistrations`, `PresentRegistrations`, `CreatedAtUtc`, `UpdatedAtUtc`, `ReturnScope`)
  - `AdminOrganizationItemViewModel(...)` + `AdminOrganizationsViewModel` (`Organizations`, `Page`, `TotalPages`)
  - `AdminUserItemViewModel(...)` + `AdminUsersViewModel` (`Users`, `Organizations`, `Page`, `TotalPages`)
- **TempData Keys & Baseline 5-Table Schema Rules:**
  - `Approve` / `Return` redirect to `Admin/Events/Pending` (preserving `page > 1`) with `TempData["SuccessMessage"] = "Event approved."`, `TempData["InfoMessage"] = "Event returned to the organization."`, or `TempData["ErrorMessage"]`.
  - `Event.ReturnReason` (`nvarchar(1000)`, nullable via `AddEventReturnReason`) persists the latest return reason on `Return`, displays in `Admin/Events/Details/{id}`, `Organizations/Manage`, `Organizations/Events/Edit/{id}`, and `/live/notifications`, and clears on resubmit/approval.
  - `Verify` (`Pending` → `Verified`, `TempData["SuccessMessage"] = "Organization verified."`), `Reject` (`Pending` → `Suspended`, `TempData["InfoMessage"] = "Organization rejected."`), and `Restore` (`Suspended` → `Verified`, `TempData["SuccessMessage"] = "Organization restored and verified."`) evict `CacheKeys.VerifiedOrganizations` + `CacheKeys.PublicEventsTag` and notify all workspaces.
  - `SetRole` validates `AppRoles.All`, short-circuits with `TempData["InfoMessage"] = "No role changes were needed."`, blocks self-demotion and last-administrator removal (`TempData["ErrorMessage"]`), rotates `SecurityStamp`, marks `RoleRevocationTracker`, and sets `TempData["SuccessMessage"] = "User role updated."`.

---

## Live Updates & Realtime Notifications

- **Routes & HTTP Methods (`LiveController`, `[ResponseCache(NoStore = true)]`):**
  - `GET /live/version` (`[AllowAnonymous]`, `[EnableRateLimiting("live-version")]`) — returns `{ version, authenticated, role }`.
  - `GET /live/stream` (`[AllowAnonymous]`, `[EnableRateLimiting("live-stream")]`, `text/event-stream`, `X-Accel-Buffering: no`) — pushes live version snapshots and session revocation frames.
  - `GET /live/notifications` (`[Authorize]`, `[EnableRateLimiting("live-version")]`) — returns role-scoped `{ version, role, items }` (max 15 items sorted by `timestampUtc` descending; each item `{ id, kind, title, message, href, timestampUtc }`; anonymous/revoked sessions receive `401 Unauthorized` or redirect).
- **Role-Scoped Rules (PII-free `AsNoTracking()` SQL projections):**
  - **Administrator:** pending organizations (`/Admin/Organizations`) + pending events (`/Admin/Events/Details/{eventId}?returnScope=pending`).
  - **Organization:** org verification status + recent moderated events (`Approved` → participants, `Rejected` → edit) + active confirmed registration counts.
  - **Student:** upcoming confirmed RSVPs (`/Attendance/Ticket/{registrationId}`) + attendance check-ins (`/Registrations/Mine`) + newly published upcoming approved events (`/Events/Details/{eventId}`).
- **Client Integration:** `Views/Shared/_Layout.cshtml` renders `data-notif-root`; `wwwroot/js/site.js` subscribes to `/live/stream`, fetches `/live/notifications`, persists read state in `localStorage`, and surfaces clickable toasts.
