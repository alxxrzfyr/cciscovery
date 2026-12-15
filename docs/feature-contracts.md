# Feature Contracts

This document is the authoritative **Live Contract Reference** for `src/CCIScovery.Web/`. All core backend and frontend slices (`BE-L1`..`BE-L5`, `BE-C1`..`BE-C5`, `FE-A1`..`FE-A6`) are **live on `dev`**; preserve every `@model`, route, `asp-action`, `asp-for`/`name`, `TempData` key, and antiforgery binding below during any backend/frontend polish or bug fix. See [`roadmap.md`](roadmap.md), [`mvc-development-guide.md`](mvc-development-guide.md), [`frontend-ui-guide.md`](frontend-ui-guide.md), and [ADR 0004](decisions/0004-standard-mvc-folder-structure.md).

## Contract boundary & 2-stage handoff rules

1. **Stage 1 (Backend Task PR — Levy or Charles):** Owns the `sealed` Controller, `sealed` ViewModels, pure Helpers, xUnit tests, and **minimal unstyled placeholder `.cshtml` views** (bare semantic HTML + exact `asp-action`, `asp-for`/`name`, and antiforgery).
2. **Stage 2 (Frontend UI PR — Alex Berin):** Replaces/styles the Razor views in `Views/` and `wwwroot/`, preserving every `@model`, route, `asp-action`, `asp-for`/`name`, and antiforgery binding defined below.
3. **Standard `TempData` flash alert keys (wired in `FE-A1` inside `Views/Shared/_Layout.cshtml`):**
   - `TempData["SuccessMessage"]` — completed mutations (registered, cancelled, bookmarked, saved, submitted, approved, verified, checked in)
   - `TempData["ErrorMessage"]` — rejected transitions, capacity/race failures, invalid input, self-demotion guard
   - `TempData["InfoMessage"]` — idempotent or informational notices (already checked in, returned event notice)

---

## Current status

| Feature | Status | Entry routes | Backend Owner (Stage 1) | Frontend Owner (Stage 2) | Task IDs | Primary files |
| --- | --- | --- | --- | --- | --- | --- |
| `Events` | **Live** (discovery, search, filters, details, registration status hook) | `GET /`, `GET /Events`, `GET /Events/Details/{id}` | Levy Delos Reyes (`BE-L2`) | Alex Berin (`FE-A2`) | `BE-L2`, `FE-A2` | `Controllers/EventsController.cs`, `Models/ViewModels/EventViewModels.cs`, `Views/Events/` |
| `Auth` | **Live** (unified login, student registration, organization self-registration, logout, access denied, role-aware navigation) | `GET/POST /Auth/Login`, `GET/POST /Auth/Register`, `GET/POST /Auth/RegisterOrganization`, `POST /Auth/Logout`, `GET /Auth/AccessDenied` | Scaffold baseline | Alex Berin (`FE-A3`) | `FE-A3` | `Controllers/AuthController.cs`, `Models/ViewModels/AuthViewModels.cs`, `Views/Auth/` |
| `Registrations` | **Live** (create, cancel, my registrations, styled workspace) | `POST /Registrations/Create`, `POST /Registrations/Cancel/{id}`, `GET /Registrations/Mine` | Levy Delos Reyes (`BE-L1`, `BE-L2`) | Alex Berin (`FE-A4`) | `BE-L1`, `BE-L2`, `FE-A4` | `Controllers/RegistrationsController.cs`, `Models/ViewModels/RegistrationViewModels.cs`, `Views/Registrations/Mine.cshtml` |
| `Bookmarks` | **Live** (bookmarks toggle, my bookmarks, `/Schedule` conflict detection, styled workspace) | `POST /Bookmarks/Toggle`, `GET /Bookmarks/Mine`, `GET /Schedule` | Levy Delos Reyes (`BE-L3`, `BE-L4`) | Alex Berin (`FE-A4`) | `BE-L3`, `BE-L4`, `FE-A4` | `Controllers/BookmarksController.cs`, `Models/ViewModels/BookmarkViewModels.cs`, `Helpers/ScheduleConflictDetector.cs`, `Views/Bookmarks/` |
| `Attendance` | **Live** (QR ticket & organizer check-in backend + styled UI) | `GET /Attendance/Ticket/{registrationId}`, `GET /Attendance/Scan/{eventId}`, `POST /Attendance/CheckIn` | Levy Delos Reyes (`BE-L5`, QA: Charlotte Almieda) | Alex Berin (`FE-A6`) | `BE-L5`, `FE-A6` | `Controllers/AttendanceController.cs`, `Models/ViewModels/AttendanceViewModels.cs`, `Views/Attendance/` |
| `Organizations` | **Live** (public verified profile & event feed, pending/suspended onboarding states, styled workspace, draft create/edit, submit, participants, profile, check-in entry points) | `GET /Organizations/{id}`, `GET /Organizations/{id}/Logo`, `GET /Organizations/Manage`, `GET/POST /Organizations/Events/Create`, `GET/POST /Organizations/Events/Edit/{id}`, `POST /Organizations/Events/Submit/{id}`, `GET /Organizations/Events/Participants/{id}`, `GET/POST /Organizations/Profile` | Charles Galano (`BE-C1`, `BE-C2`) | Alex Berin (`FE-A5`) | `BE-C1`, `BE-C2`, `FE-A5` | `Controllers/OrganizationsController.cs`, `Models/ViewModels/OrganizationViewModels.cs`, `Views/Organizations/` |
| `Admin` | **Live** (dashboard, pending & approved event moderation, read-only event inspection, organization verification & rejection, user role management, styled workspace) | `GET /Admin`, `GET /Admin/Events/Pending`, `GET /Admin/Events/Approved`, `GET /Admin/Events/Details/{id}`, `POST /Admin/Events/Approve/{id}`, `POST /Admin/Events/Return/{id}`, `GET /Admin/Organizations`, `POST /Admin/Organizations/Verify/{id}`, `POST /Admin/Organizations/Reject/{id}`, `GET /Admin/Users`, `POST /Admin/Users/SetRole` | Charles Galano (`BE-C3`, `BE-C4`, `BE-C5`) | Alex Berin (`FE-A5`) | `BE-C3`, `BE-C4`, `BE-C5`, `FE-A5` | `Controllers/AdminController.cs`, `Models/ViewModels/AdminViewModels.cs`, `Views/Admin/` |
| `Live Updates` | **Live** (SSE live version sync, role-scoped realtime in-app notifications for Admin, Organization, and Student) | `GET /live/version`, `GET /live/stream`, `GET /live/notifications` | Polish baseline | Alex Berin | Post-MVP Polish | `Controllers/LiveController.cs`, `Helpers/LiveUpdateTracker.cs`, `Views/Shared/_Layout.cshtml`, `wwwroot/js/site.js` |
| `Shared` | **Live** (layout, flash alerts, role-aware navigation, error page) | `_Layout.cshtml`, `Error.cshtml`, `_ValidationScriptsPartial.cshtml` | Scaffold baseline | Alex Berin (`FE-A1`) | `FE-A1` | `Controllers/ErrorController.cs`, `Views/Shared/`, `wwwroot/` |

---

## Shared & Events Contracts (`FE-A1`, `FE-A2`, `BE-L2`)

- **Shared Flash Alerts (`FE-A1`):** `Views/Shared/_Layout.cshtml` renders dismissible Bootstrap alert banners whenever `TempData["SuccessMessage"]`, `TempData["ErrorMessage"]`, or `TempData["InfoMessage"]` is non-empty.
- **Event Details Student Status Hook (`BE-L2`):**
  - Scoped additions to `EventDetailViewModel` (`src/CCIScovery.Web/Models/ViewModels/EventViewModels.cs`):
    - `public bool IsRegistered { get; init; }`
    - `public int? CurrentRegistrationId { get; init; }`
    - `public bool IsBookmarked { get; init; }`
  - `EventsController.Details(int id, CancellationToken)` checks the signed-in user's ID (when authenticated) via `AsNoTracking()` queries to populate `IsRegistered` (`RegistrationStatus.Confirmed`), `CurrentRegistrationId`, and `IsBookmarked`. Anonymous requests leave them `false`/`null`/`false`. `EventDetailViewModel.OrganizationId` links to the public organization profile (`GET /Organizations/{id}`).

---

## Auth (`FE-A3`)

- **Routes & HTTP Methods:**
  - `GET /Auth/Login` & `POST /Auth/Login` — unified login for all roles (`Student`, `Organization`, `Administrator`).
  - `GET /Auth/Register` & `POST /Auth/Register` — public **Student-only** self-registration (always assigns `AppRoles.Student`).
  - `GET /Auth/RegisterOrganization` & `POST /Auth/RegisterOrganization` — public **Organization** self-registration (`multipart/form-data`, rate-limited under `"auth-register"`, `[ValidateAntiForgeryToken]`).
  - `POST /Auth/Logout` & `GET /Auth/AccessDenied`.
- **Organization Registration Input & Rules (`RegisterOrganizationViewModel` in `src/CCIScovery.Web/Models/ViewModels/AuthViewModels.cs`):**
  - Inputs: `OrganizationName`, `ShortCode` (normalized uppercase and unique), `Bio`, optional `LogoFile` (validated before DB write via `PosterStorage.ValidateAsync`, PNG/JPG/WebP up to 5 MB, and saved via `ProfileImages`), `Email`, `Password`, `ConfirmPassword`, `AcceptTerms`, optional `ReturnUrl`.
  - Atomically creates a `OrganizationStatus.Pending` `Organization` (storing `OrganizationName`, `ShortCode`, `Bio`, and `ContactEmail = Email`) and an `ApplicationUser` (`FullName = OrganizationName`, `OrganizationId = org.OrganizationId`) assigned to `AppRoles.Organization`, rolling back cleanly on duplicate email/short code or Identity failure so no orphan rows remain.
  - Saves optional logo via `ProfileImages.Organization(org.OrganizationId)`, signs the organization account in, notifies Admin and Organization workspaces in real time, emits a `[LoggerMessage]` audit log (IDs only, no PII), sets `TempData["InfoMessage"]`, and redirects to `/Organizations/Manage` (or validated local `ReturnUrl`).

---

## Registrations (`BE-L1`, `BE-L2`, `FE-A4`)

**Backend Owner:** Levy Delos Reyes (`BE-L1`, `BE-L2`). **Frontend Owner:** Alex Berin (`FE-A4`). **Status:** Live (merged to `dev`).

Lets a signed-in student register for an approved event, see their registrations, and cancel.

- **Routes & HTTP Methods:**
  - `POST /Registrations/Create` (`BE-L1`)
  - `POST /Registrations/Cancel/{id:int}` (`BE-L1`)
  - `GET /Registrations/Mine` (`BE-L2`)
- **Policy:** `[Authorize(Policy = AppPolicies.RequireStudent)]` on `RegistrationsController`. All `POST` actions use `[ValidateAntiForgeryToken]`.
- **POST Form Input Names:**
  - `Create`: `eventId` (`int eventId`), optional `returnUrl` (`string? returnUrl`, guarded with `Url.IsLocalUrl`)
  - `Cancel`: route `id` (`int id`), optional `returnUrl` (`string? returnUrl`, guarded with `Url.IsLocalUrl`)
- **ViewModel Contract (`src/CCIScovery.Web/Models/ViewModels/RegistrationViewModels.cs`):**
  - `public sealed record StudentRegistrationItemViewModel(int RegistrationId, int EventId, string EventTitle, string OrganizationShortCode, DateTime StartDateUtc, DateTime EndDateUtc, string Venue, RegistrationStatus Status, AttendanceStatus AttendanceStatus);`
  - `public sealed class MyRegistrationsViewModel { public required IReadOnlyList<StudentRegistrationItemViewModel> Registrations { get; init; } }`
- **TempData Keys & Redirects:**
  - `Create` redirects to `Events/Details/{eventId}` (or `Registrations/Mine` / validated local `returnUrl`) with `TempData["SuccessMessage"]` on success or `TempData["ErrorMessage"]` when closed/full/duplicate.
  - `Cancel` redirects to `Registrations/Mine` (or validated local `returnUrl`) with `TempData["SuccessMessage"]` (or `TempData["ErrorMessage"]` if invalid).
- **Entities & Helpers touched:** `Registration` (create, update status), `Event` (read capacity and deadline), `EventCapacityCalculator` (`Helpers/EventCapacityCalculator.cs`).
- **Rules, in this order:**
  1. The event exists and `Status == EventStatus.Approved` (otherwise `NotFound()`).
  2. `nowUtc <= RegistrationDeadlineUtc` (`TimeProvider`).
  3. Confirmed registrations are below `Capacity` using `EventCapacityCalculator.IsRegistrationOpen(...)` — do not duplicate the formula.
  4. The student has no `Confirmed` registration for this event. If the student has a `Cancelled` row for `(UserId, EventId)`, flip `Status` back to `RegistrationStatus.Confirmed`, reset `AttendanceStatus = AttendanceStatus.Pending`, `CheckedInAtUtc = null`, and generate a fresh `CheckInToken` instead of inserting, because `(UserId, EventId)` is unique.
  5. Handle the last-seat race by catching `DbUpdateException`, re-checking capacity/existing row, and returning a friendly `TempData["ErrorMessage"]` (never a 500).
  6. Generate `CheckInToken` with `RandomNumberGenerator.GetHexString(32)` (or `Convert.ToHexString(RandomNumberGenerator.GetBytes(16))`), never derived from `UserId`.
  7. `Cancel` verifies `registration.UserId == currentUserId` (otherwise `NotFound()` / `Forbid()`).
- **Done when:** a student registers once, seats left drops by one on `Events/Details/{id}`, a second attempt shows a friendly message, cancelling frees the seat, a student cannot cancel another student's registration, `BE-L1`/`BE-L2` integration tests in `tests/CCIScovery.Tests/Integration/RegistrationsTests.cs` pass, and `FE-A4` wires the live forms in `Views/Events/Details.cshtml` & `Views/Registrations/Mine.cshtml`.

---

## Bookmarks & Personal Schedule (`BE-L3`, `BE-L4`, `FE-A4`)

**Backend Owner:** Levy Delos Reyes (`BE-L3`, `BE-L4`). **Frontend Owner:** Alex Berin (`FE-A4`). **Status:** Live (merged to `dev`).

Lets a signed-in student save approved events and view a chronological personal schedule with overlap conflict warnings.

- **Routes & HTTP Methods:**
  - `POST /Bookmarks/Toggle` (`BE-L3`)
  - `GET /Bookmarks/Mine` (`BE-L3`)
  - `GET /Schedule` (`[HttpGet("/Schedule")]` on `BookmarksController`, `BE-L4`)
- **Policy:** `[Authorize(Policy = AppPolicies.RequireStudent)]`. All `POST` actions use `[ValidateAntiForgeryToken]`.
- **POST Form Input Names:**
  - `Toggle`: `eventId` (`int eventId`), optional `returnUrl` (`string? returnUrl`, guarded with `Url.IsLocalUrl`)
- **ViewModel & Helper Contracts (`src/CCIScovery.Web/Models/ViewModels/BookmarkViewModels.cs`, `src/CCIScovery.Web/Helpers/ScheduleConflictDetector.cs`):**
  - `public sealed record BookmarkedEventItemViewModel(int EventId, string Title, string OrganizationShortCode, EventCategory Category, DateTime StartDateUtc, DateTime EndDateUtc, string Venue, int Capacity, int ConfirmedRegistrations, DateTime SavedAtUtc);`
  - `public sealed class MyBookmarksViewModel { public required IReadOnlyList<BookmarkedEventItemViewModel> Bookmarks { get; init; } }`
  - `public sealed record ScheduleItemViewModel(int EventId, string Title, string OrganizationShortCode, DateTime StartDateUtc, DateTime EndDateUtc, string Venue, bool IsRegistered, bool IsBookmarked, bool HasConflict, IReadOnlyList<string> ConflictingEventTitles);`
  - `public sealed class PersonalScheduleViewModel { public required IReadOnlyList<ScheduleItemViewModel> Items { get; init; } }`
  - `ScheduleConflictDetector` (pure `public static class` in `Helpers/`): detects overlapping intervals (`a.StartDateUtc < b.EndDateUtc && b.StartDateUtc < a.EndDateUtc`) across distinct events so unit tests cover exact boundaries (adjacent end == start does not conflict).
- **TempData Keys & Redirects:**
  - `Toggle`: `TempData["SuccessMessage"]` ("Event bookmarked." / "Bookmark removed.") or `TempData["ErrorMessage"]` if unavailable; redirects to local `returnUrl` or `Bookmarks/Mine`.
- **Entities touched:** `Bookmark` (create, delete), `Registration` (read `Confirmed` for `/Schedule`), `Event` (read `Approved`).
- **Rules:**
  - Only `EventStatus.Approved` events can be bookmarked (return `NotFound()` or reject unapproved events).
  - Toggling an existing bookmark deletes it; toggling an absent bookmark inserts it. Catch `DbUpdateException` on concurrent double-toggle and report `TempData["InfoMessage"]` / `"SuccessMessage"` cleanly.
  - `/Schedule` merges upcoming `Bookmarked` and `Confirmed` `Registered` `Approved` events, deduplicates by `EventId` (`IsRegistered` / `IsBookmarked` flags), orders by `StartDateUtc`, and marks overlapping items via `ScheduleConflictDetector`.
- **Done when:** a student toggles bookmarks on/off, `/Bookmarks/Mine` and `/Schedule` show only the signed-in student's events in `StartDateUtc` order with accurate conflict flags, unit tests in `ScheduleConflictDetectorTests.cs` and integration tests in `BookmarksTests.cs` pass, and `FE-A4` styles the views.

---

## Attendance (`BE-L5`, `FE-A6`)

**Backend Owner:** Levy Delos Reyes (`BE-L5`). **QA:** Charlotte Almieda. **Frontend Owner:** Alex Berin (`FE-A6`). **Status:** Live (merged to `dev`).

Shows a student their event-specific QR ticket and lets an organizer scan it to record attendance.

- **Routes & HTTP Methods:**
  - `GET /Attendance/Ticket/{registrationId:int}` (student, `BE-L5`)
  - `GET /Attendance/Scan/{eventId:int}` (organizer, `BE-L5`)
  - `POST /Attendance/CheckIn` (organizer, `BE-L5`)
- **Policies:**
  - `Ticket`: `[Authorize(Policy = AppPolicies.RequireStudent)]` — must verify `registration.UserId == currentUserId` and `registration.Status == RegistrationStatus.Confirmed` (otherwise `NotFound()`).
  - `Scan` and `CheckIn`: `[Authorize(Policy = AppPolicies.RequireOrganization)]` with `[ValidateAntiForgeryToken]` on `CheckIn` — must verify the signed-in organizer's `ApplicationUser.OrganizationId == event.OrganizationId`.
- **POST Form Input Names:**
  - `CheckIn`: `eventId` (`int eventId`), `token` (`string token`)
- **ViewModel Contract (`src/CCIScovery.Web/Models/ViewModels/AttendanceViewModels.cs`):**
  - `public sealed class AttendanceTicketViewModel { public required int RegistrationId { get; init; } public required int EventId { get; init; } public required string EventTitle { get; init; } public required string OrganizationShortCode { get; init; } public required DateTime StartDateUtc { get; init; } public required string Venue { get; init; } public required string CheckInToken { get; init; } public required AttendanceStatus AttendanceStatus { get; init; } public string? QrSvgOrDataUri { get; init; } }`
  - `public sealed class AttendanceScanViewModel { public required int EventId { get; init; } public required string EventTitle { get; init; } public required int ConfirmedCount { get; init; } public required int PresentCount { get; init; } public string? Token { get; set; } }`
- **TempData Keys & Redirects:**
  - `CheckIn` redirects to `Attendance/Scan/{eventId}` with `TempData["SuccessMessage"]` on check-in, `TempData["InfoMessage"]` when already `Present`, or `TempData["ErrorMessage"]` when token is unknown, belongs to another event, or registration is `Cancelled`.
- **Entities touched:** `Registration` (read `CheckInToken`, set `AttendanceStatus = AttendanceStatus.Present` and `CheckedInAtUtc = clock.GetUtcNow().UtcDateTime`).
- **QR payload & Package Gate:** Encode the opaque `CheckInToken` **only** (never names, emails, or IDs). If adding a small QR library NuGet package (e.g. QRCoder) instead of pure SVG/client rendering, **pause and obtain Alex Berin's ADR approval** in `docs/decisions/` before editing `Directory.Packages.props` or `.csproj`.
- **Rules:** token must exist, belong to `eventId`, and have `Status == RegistrationStatus.Confirmed`; a second scan of an already `Present` registration returns an "already checked in" `TempData["InfoMessage"]` and preserves the original `CheckedInAtUtc`.
- **Done when:** valid scan flips `AttendanceStatus` to `Present` with timestamp, invalid/other-event/cancelled tokens are rejected cleanly, cross-student ticket access and cross-org scan access are blocked, and `AttendanceTests.cs` + `FE-A6` pass.

---

## Organizations (`BE-C1`, `BE-C2`, `FE-A5`)

**Backend Owner:** Charles Galano (`BE-C1`, `BE-C2`). **Frontend Owner:** Alex Berin (`FE-A5`). **Status:** Live (merged to `dev`).

`OrganizationsController.Manage` proves the `RequireOrganization` boundary. This feature delivers draft creation/editing, submission for approval, participant rosters, and organization profile updates.

- **Routes & HTTP Methods:**
  - `GET /Organizations/{id:int}` (`Show`, `[AllowAnonymous]`, optional `scope`: `all`, `upcoming`, `past`, optional `page`) — public verified organization profile and approved event feed.
  - `GET /Organizations/{id:int}/Logo` (`PublicLogo`, `[AllowAnonymous]`, `[AllowPrivateRevalidation]`) — serves the uploaded logo for a verified organization (`404 Not Found` for unverified or missing logos).
  - `GET /Organizations/Manage` (exists; upgraded in `BE-C1` to list org events)
  - `GET /Organizations/Events/Create` & `POST /Organizations/Events/Create` (`BE-C1`)
  - `GET /Organizations/Events/Edit/{id:int}` & `POST /Organizations/Events/Edit/{id:int}` (`BE-C1`)
  - `POST /Organizations/Events/Submit/{id:int}` (`BE-C2`)
  - `GET /Organizations/Events/Participants/{id:int}` (`BE-C2`)
  - `GET /Organizations/Profile` & `POST /Organizations/Profile` (`BE-C2`)
  - `GET /Organizations/Logo` & `POST /Organizations/Logo` (upload or remove the signed-in organization's logo via `ProfileImages`)
- **Policy:** `[Authorize(Policy = AppPolicies.RequireOrganization)]` on organizer management actions; `Show` and `PublicLogo` are `[AllowAnonymous]` and strictly gated to `OrganizationStatus.Verified` (`Pending` and `Suspended` organizations return `404 Not Found`). Every `POST` uses `[ValidateAntiForgeryToken]`. Every organizer query and mutation scopes to `ApplicationUser.OrganizationId` (administrators remain moderation-only under `/Admin`).
- **POST Form Input Names:**
  - `Create` / `Edit`: `Title`, `Description`, `Category`, `EventType`, `StartDateLocal`, `EndDateLocal`, `RegistrationDeadlineLocal`, `Venue`, `VenueMapUrl`, `Capacity`, optional `PosterFile` (PNG/JPG/WebP up to 5 MB; `Edit` also accepts `RemovePoster`) (dates converted from Philippine time UTC+8 to UTC before saving)
  - `Submit`: route `id` (`int id`)
  - `Profile`: `Name`, `ShortCode`, `Description`, `ContactEmail`
- **ViewModel Contracts (`src/CCIScovery.Web/Models/ViewModels/OrganizerWorkspaceViewModel.cs` & `OrganizationViewModels.cs`):**
  - Upgrade `OrganizerWorkspaceViewModel` (keeping `FullName` and `OrganizationName` compatibility) or compose `OrganizerEventRowViewModel(int EventId, string Title, EventStatus Status, DateTime StartDateUtc, int Capacity, int ConfirmedRegistrations)` + `OrganizationStatus? OrganizationStatus` for `Manage.cshtml`.
  - `OrganizationEventInputModel` (`sealed class` with data annotations for `Title`, `Description`, `Category`, `EventType`, `StartDateLocal`, `EndDateLocal`, `RegistrationDeadlineLocal`, `Venue`, `VenueMapUrl`, `Capacity`, plus `int? EventId` for edit).
  - `EventParticipantRowViewModel(int RegistrationId, string FullName, string? StudentNumber, string? ProgramCode, AttendanceStatus AttendanceStatus, DateTime RegisteredAtUtc)` and `EventParticipantsViewModel` (`EventId`, `EventTitle`, `Capacity`, `ConfirmedCount`, `RemainingSeats`, `Participants`).
  - `OrganizationProfileInputModel` (`OrganizationId`, `Name`, `ShortCode`, `Description`, `ContactEmail`, `Status`).
  - `OrganizationPublicProfileViewModel` (`OrganizationId`, `Name`, `ShortCode`, `Description`, `ContactEmail`, `HasLogo`, `Events` (`IReadOnlyList<EventCardViewModel>`), `Scope`, `AllCount`, `UpcomingCount`, `PastCount`, `Page`, `TotalPages`).
- **TempData Keys & Redirects:**
  - `Create` / `Edit` / `Submit` / `Profile` redirect to `Organizations/Manage` (or `Organizations/Profile`) with `TempData["SuccessMessage"]` on success or `TempData["ErrorMessage"]` when organization is unverified/unlinked or status transition is invalid.
- **Entities touched:** `Event` (create/update), `Organization` (read/update profile), `Registration` (read participants).
- **Workflow & Validation Rules:**
  - `Manage` renders status-aware onboarding states: `OrganizationStatus.Pending` shows a dedicated **Pending Administrator Approval** onboarding screen (3-step verification stepper, submitted organization summary card, and profile/FAQ links) that unlocks automatically in real time when verified; `OrganizationStatus.Suspended` shows a **Not Approved / Suspended** status panel; `OrganizationStatus.Verified` renders the full Organizer workspace with event actions and a `"View public page"` link (`GET /Organizations/{id}`).
  - `Show` and `PublicLogo` return `404 Not Found` unless the organization exists with `Status == OrganizationStatus.Verified`; `Show` lists only `EventStatus.Approved` events across `all`, `upcoming`, and `past` scopes (12 per page) with student registration/bookmark state hydrated when signed in as `AppRoles.Student`.
  - `Create` always saves `EventStatus.Draft` with `CreatedByUserId` and `OrganizationId` set from the signed-in user.
  - `Edit` is permitted only when `Event.OrganizationId` matches and `Status` is `EventStatus.Draft` or `EventStatus.Rejected` (returned). Never allow an organizer action to set `EventStatus.Approved`.
  - `Submit` moves `Draft`/`Rejected` → `EventStatus.PendingApproval` **only** when `Organization.Status == OrganizationStatus.Verified` (otherwise reject with `TempData["ErrorMessage"]`).
  - Validation: `EndDateUtc > StartDateUtc`, `RegistrationDeadlineUtc <= StartDateUtc`, `Capacity >= 1`, and if `VenueMapUrl` is provided, `Uri.TryCreate(..., UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps`.
- **Done when:** an organizer creates a draft, edits it, submits it when verified, views confirmed participants with remaining seats, cannot view/edit/submit another organization's event, and `OrganizationsTests.cs` + `FE-A5` pass.

---

## Admin (`BE-C3`, `BE-C4`, `BE-C5`, `FE-A5`)

**Backend Owner:** Charles Galano (`BE-C3`, `BE-C4`, `BE-C5`). **Frontend Owner:** Alex Berin (`FE-A5`). **Status:** Live (merged to `dev`).

`AdminController.Index` shows live counts and proves the `RequireAdministrator` boundary. Moderation and role assignment belong here.

- **Routes & HTTP Methods:**
  - `GET /Admin` (exists)
  - `GET /Admin/Events/Pending` (`BE-C3`)
  - `GET /Admin/Events/Approved` (optional `scope`: `all`, `upcoming`, `past`)
  - `GET /Admin/Events/Details/{id:int}` (optional `returnScope`: `pending`, `all`, `upcoming`, `past`; read-only event inspection across all statuses, with inline Approve/Return forms when `Status == EventStatus.PendingApproval`)
  - `POST /Admin/Events/Approve/{id:int}` (`BE-C3`)
  - `POST /Admin/Events/Return/{id:int}` (`BE-C3`)
  - `GET /Admin/Organizations` (`BE-C4`)
  - `POST /Admin/Organizations/Verify/{id:int}` (`BE-C4`)
  - `POST /Admin/Organizations/Reject/{id:int}`
  - `GET /Admin/Users` (`BE-C5`)
  - `POST /Admin/Users/SetRole` (`BE-C5`)
- **Policy:** `[Authorize(Policy = AppPolicies.RequireAdministrator)]` on `AdminController`. All `POST` actions use `[ValidateAntiForgeryToken]`.
- **POST Form Input Names:**
  - `Approve`: route `id` (`int id`), optional `page` (`int? page`)
  - `Return`: route `id` (`int id`), `reason` (`string reason`), optional `page` (`int? page`)
  - `Verify`: route `id` (`int id`), optional `page` (`int? page`)
  - `Reject`: route `id` (`int id`), optional `page` (`int? page`)
  - `SetRole`: `userId` (`int userId`), `role` (`string role`), optional `organizationId` (`int? organizationId`), optional `page` (`int? page`)
- **ViewModel Contracts (`src/CCIScovery.Web/Models/ViewModels/AdminViewModels.cs`):**
  - `PendingEventModerationItemViewModel(int EventId, string Title, string OrganizationName, string OrganizationShortCode, EventCategory Category, DateTime StartDateUtc, DateTime EndDateUtc, int Capacity, string Venue, string Description = "", EventType EventType = EventType.OnSite, DateTime? RegistrationDeadlineUtc = null, string? VenueMapUrl = null)`
  - `AdminPendingEventsViewModel { public required IReadOnlyList<PendingEventModerationItemViewModel> Events { get; init; } public int Page { get; init; } public int TotalPages { get; init; } }`
  - `ApprovedEventItemViewModel(int EventId, string Title, string OrganizationName, string OrganizationShortCode, EventCategory Category, DateTime StartDateUtc, DateTime EndDateUtc, string Venue, int Capacity, int ConfirmedRegistrations, bool IsPast)`
  - `AdminApprovedEventsViewModel { public required IReadOnlyList<ApprovedEventItemViewModel> Events { get; init; } public string Scope { get; init; } public int AllCount { get; init; } public int UpcomingCount { get; init; } public int PastCount { get; init; } public int Page { get; init; } public int TotalPages { get; init; } }`
  - `AdminEventDetailsViewModel` (`EventId`, `Title`, `Description`, `OrganizationName`, `OrganizationShortCode`, `OrganizationStatus`, `Category`, `EventType`, `Status`, `StartDateUtc`, `EndDateUtc`, `RegistrationDeadlineUtc`, `Venue`, `VenueMapUrl`, `PosterPath`, `Capacity`, `ConfirmedRegistrations`, `PresentRegistrations`, `CreatedAtUtc`, `UpdatedAtUtc`, `ReturnScope`)
  - `AdminOrganizationItemViewModel(int OrganizationId, string Name, string ShortCode, string? ContactEmail, OrganizationStatus Status, int EventCount, DateTime CreatedAtUtc, string Description = "")`
  - `AdminOrganizationsViewModel { public required IReadOnlyList<AdminOrganizationItemViewModel> Organizations { get; init; } public int Page { get; init; } public int TotalPages { get; init; } }`
  - `AdminUserItemViewModel(int UserId, string FullName, string Email, string Role, int? OrganizationId, string? OrganizationName)`
  - `AdminUsersViewModel { public required IReadOnlyList<AdminUserItemViewModel> Users { get; init; } public required IReadOnlyList<OrganizationOption> Organizations { get; init; } public int Page { get; init; } public int TotalPages { get; init; } }`
- **TempData Keys & Redirects:**
  - `Approve` / `Return` redirect to `Admin/Events/Pending` (preserving optional `page`) with `TempData["SuccessMessage"]` / `TempData["InfoMessage"]` (or `TempData["ErrorMessage"]` if not `PendingApproval`, organization is unverified, event already ended, or missing reason).
  - `Verify` redirects to `Admin/Organizations` (preserving optional `page`) with `TempData["SuccessMessage"] = "Organization verified."` (or `TempData["ErrorMessage"]` if not `Pending`).
  - `Reject` redirects to `Admin/Organizations` (preserving optional `page`) with `TempData["InfoMessage"] = "Organization rejected."` (or `TempData["ErrorMessage"] = "Only pending organizations can be rejected."` if not `Pending`).
  - `SetRole` redirects to `Admin/Users` (preserving optional `page`) with `TempData["SuccessMessage"]`, `TempData["InfoMessage"]` (when no changes were needed), or `TempData["ErrorMessage"]` (self-demotion guard, last-administrator guard, or invalid role/organization).
- **BE-C3 Baseline 5-Table Schema Note:**
  - `src/CCIScovery.Web/Models/Event.cs` has **no** `ReturnReason` column in the 5-table MVP baseline (`AspNetUsers`, `Organizations`, `Events`, `Registrations`, `Bookmarks`).
  - Do **not** add a column or EF Core migration in `BE-C3`. On `POST /Admin/Events/Return/{id}`, validate `reason`, set `Event.Status = EventStatus.Rejected` and `UpdatedAtUtc = clock.GetUtcNow().UtcDateTime`, emit a structured `[LoggerMessage]` Information audit log with `EventId` and the return reason (never logging user PII), and set a `TempData["InfoMessage"]` / `TempData["SuccessMessage"]` notice.
- **Entities touched:** `Event` (`Status`), `Organization` (`Status`), `ApplicationUser` and Identity roles (`UserManager<ApplicationUser>`).
- **Rules:**
  - Only `EventStatus.PendingApproval` events from `OrganizationStatus.Verified` organizations with `EndDateUtc > nowUtc` can be approved (`EventStatus.Approved`), enforced atomically in the `ExecuteUpdateAsync` predicate. Only `EventStatus.PendingApproval` events can be returned (`EventStatus.Rejected`).
  - Log approvals, returns, organization verification/rejection, and role updates via `[LoggerMessage]` at `Information` level using IDs only (no personal data).
  - `Verify` atomically moves `OrganizationStatus.Pending` → `OrganizationStatus.Verified`, and `Reject` atomically moves `OrganizationStatus.Pending` → `OrganizationStatus.Suspended`; both evict `CacheKeys.VerifiedOrganizations` and `CacheKeys.PublicEventsTag` and notify all workspaces via `liveUpdates.NotifyAllWorkspacesChanged()`. `Organizations` lists `Pending` first, then `Verified`, then `Suspended`.
  - `SetRole` validates `role` against `AppRoles.All`, short-circuits with `TempData["InfoMessage"]` when role and organization are unchanged (avoiding unnecessary `SecurityStamp` rotation or self-logout), blocks an administrator from removing their own `AppRoles.Administrator` role, and prevents demoting the last remaining `Administrator`.
- **Done when:** the core demo flow works end to end (organization creates & submits, admin approves, event appears in public discovery), non-admin access to every `/Admin/*` route is denied, self-demotion is blocked, and `AdminTests.cs` + `FE-A5` pass.

---

## Live Updates & Realtime Notifications

Provides instant cross-role workspace synchronization and an app-shell notification feed across `Administrator`, `Organization`, and `Student` accounts using the existing 5-table schema and `LiveUpdateTracker`.

- **Routes & HTTP Methods:**
  - `GET /live/version` (`[AllowAnonymous]`, `[EnableRateLimiting("live-version")]`, `Cache-Control: no-store`) — returns `{ version, authenticated, role }`.
  - `GET /live/stream` (`[AllowAnonymous]`, `[EnableRateLimiting("live-stream")]`, SSE `text/event-stream`, `X-Accel-Buffering: no`) — pushes live version snapshots and session revocation frames over `EventSource`.
  - `GET /live/notifications` (`[Authorize]`, `[EnableRateLimiting("live-version")]`, `Cache-Control: no-store`) — returns role-scoped JSON `{ version, role, items }` (max 15 items ordered by `timestampUtc` descending; each item carries `{ id, kind, title, message, href, timestampUtc }`).
- **Role-Scoped Notification Rules (`LiveController.Notifications`):**
  - Anonymous requests are rejected (`302` redirect to `/Auth/Login` or `401` when session stamp is revoked).
  - **Administrator:** pending organizations (`Href = "/Admin/Organizations"`) and pending events (`Href = "/Admin/Events/Details/{eventId}?returnScope=pending"`).
  - **Organization:** current verification status (`Pending`, `Verified`, or `Suspended`), recent event moderation outcomes (`Approved` → participants view, `Rejected` → edit view), and active confirmed registration counts.
  - **Student:** upcoming confirmed RSVPs (`Href = "/Attendance/Ticket/{registrationId}"`), attendance check-ins (`Href = "/Registrations/Mine"`), and newly published upcoming approved events (`Href = "/Events/Details/{eventId}"`).
  - All queries use `AsNoTracking()` SQL projections and never include user PII (no emails or student numbers in notification payloads).
- **Client Integration:** `Views/Shared/_Layout.cshtml` renders the app-shell notification bell popover (`data-notif-root`) for all signed-in roles; `wwwroot/js/site.js` fetches `/live/notifications` on load and on every live SSE version bump, tracks read state in `localStorage`, and surfaces new items as clickable toasts.
