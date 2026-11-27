# Feature Contracts

This document tracks the live baseline and the remaining feature contracts to build under `src/CCIScovery.Web/`. Before starting a feature, follow [`mvc-development-guide.md`](mvc-development-guide.md) and [`frontend-ui-guide.md`](frontend-ui-guide.md).

## Current status

| Feature | Status | Entry routes | Owners | Primary files |
| --- | --- | --- | --- | --- |
| `Events` | **Live (tracer bullet)** | `GET /`, `GET /Events`, `GET /Events/Details/{id}` | Scaffold baseline | `Controllers/EventsController.cs`, `Models/ViewModels/EventViewModels.cs`, `Views/Events/` |
| `Auth` | **Live** | `GET/POST /Auth/Login`, `/Auth/Register`, `POST /Auth/Logout`, `GET /Auth/AccessDenied` | Scaffold baseline | `Controllers/AuthController.cs`, `Models/ViewModels/AuthViewModels.cs`, `Views/Auth/` |
| `Registrations` | Ready to build | `POST /Registrations/Create`, `POST /Registrations/Cancel/{id}`, `GET /Registrations/Mine` | Charles, Levy | Contract below |
| `Bookmarks` | Ready to build | `POST /Bookmarks/Toggle`, `GET /Bookmarks/Mine`, `GET /Schedule` | Charles, Levy | Contract below |
| `Attendance` | Ready to build | `GET /Attendance/Ticket/{registrationId}`, `GET /Attendance/Scan/{eventId}`, `POST /Attendance/CheckIn` | Charles, Levy, Charlotte | Contract below |
| `Organizations` | Entry stub live | `GET /Organizations/Manage` (+ CRUD routes to add) | Charles, Levy, Xander | `Controllers/OrganizationsController.cs`, `Views/Organizations/Manage.cshtml` |
| `Admin` | Dashboard counts live | `GET /Admin` (+ approval/verification routes to add) | Charles, Levy | `Controllers/AdminController.cs`, `Views/Admin/Index.cshtml` |
| `Shared` | **Live** | `_Layout.cshtml`, `Error.cshtml`, `_ValidationScriptsPartial.cshtml` | Levy | `Controllers/ErrorController.cs`, `Views/Shared/` |

---

## Registrations

**Owner:** Charles (backend), Levy (views). **Status:** not started.

Lets a signed-in student register for an approved event, see their registration status, and cancel.

- **Routes:** `POST /Registrations/Create` (body: `eventId`), `POST /Registrations/Cancel/{id}`, `GET /Registrations/Mine`.
- **Policy:** `AppPolicies.RequireStudent` on every action. All POSTs use `[ValidateAntiForgeryToken]`.
- **Entities touched:** `Registration` (create, update status), `Event` (read capacity and deadline).
- **Rules, in this order:** the event is `Approved`; today is not past `RegistrationDeadlineUtc`; confirmed registrations are below `Capacity`; the student has no `Confirmed` registration for it. If the student has a `Cancelled` row for the same event, flip it back to `Confirmed` instead of inserting, because `(UserId, EventId)` is unique.
- **Seats:** compute with `EventCapacityCalculator`; do not duplicate the formula. Handle the last-seat race by catching `DbUpdateException` and re-checking the count.
- **Token:** generate `CheckInToken` with `RandomNumberGenerator`, hex encoded. Never reuse or derive it from the user id.
- **Done when:** a student registers once, seats left drops by one on the Event Details page, a second attempt shows a friendly message (not a 500), a cancelled registration frees its seat, a student cannot cancel someone else's registration, integration tests under `tests/CCIScovery.Tests/Integration/` cover each rule, and `Views/Events/Details.cshtml` swaps the disabled button for the real form.

---

## Bookmarks

**Owner:** Charles (backend), Levy (views). **Status:** not started.

Lets a signed-in student save events and see a personal schedule of bookmarked and registered events.

- **Routes:** `POST /Bookmarks/Toggle` (body: `eventId`), `GET /Bookmarks/Mine`, `GET /Schedule`.
- **Policy:** `AppPolicies.RequireStudent`. POSTs use `[ValidateAntiForgeryToken]`.
- **Entities touched:** `Bookmark` (create, delete), `Registration` (read, for the schedule), `Event` (read).
- **Rules:** only `Approved` events can be bookmarked; toggling twice removes the bookmark; `(UserId, EventId)` is unique, so treat a unique violation as "already bookmarked".
- **Schedule:** merge bookmarked and `Confirmed` registered events, order by `StartDateUtc`, and flag overlapping times (the conflict warning enhancement).
- **Done when:** a student can bookmark and unbookmark from the event card and details page, `/Schedule` lists upcoming bookmarked and registered events in date order, another student's bookmarks are never visible, and integration tests cover toggle on, toggle off, a pending event rejected, and anonymous access redirected to login.

---

## Attendance

**Owner:** Charles (backend), Levy (views), Charlotte (QA). **Status:** not started.

Shows a student their event-specific QR code and lets an organizer scan it to record attendance.

- **Routes:** `GET /Attendance/Ticket/{registrationId}` (student), `GET /Attendance/Scan/{eventId}` and `POST /Attendance/CheckIn` (organizer).
- **Policies:** ticket uses `RequireStudent` and must verify the registration belongs to the signed-in user; scanning uses `RequireOrganizerOrAdmin` and must verify the organizer's `OrganizationId` owns the event (administrators may scan any event).
- **Entities touched:** `Registration` (read token, set `AttendanceStatus` and `CheckedInAtUtc`).
- **QR payload:** the opaque `CheckInToken` only. Do not put names, emails or ids in the code.
- **Rules:** token must exist, belong to this event, and have `Status = Confirmed`; a second scan of a `Present` registration returns "already checked in" and does not change the timestamp.
- **Rendering:** generate the QR image server side or with a small, vetted library and justify the dependency in an ADR.
- **Done when:** a valid scan flips the registration to `Present` and records the time, a token from another event or a cancelled registration or an unknown token is rejected with a clear message, a student cannot open another student's ticket, and integration tests cover each rule.

---

## Organizations

**Owner:** Charles (backend), Levy (views), Xander (UI/UX). **Status:** workspace entry point only.

`OrganizationsController.Manage` proves the role boundary (organization representatives and administrators only). The rest of the organizer experience belongs here.

- **Routes:** `GET /Organizations/Manage` (exists), `GET/POST /Organizations/Events/Create`, `GET/POST /Organizations/Events/Edit/{id}`, `POST /Organizations/Events/Submit/{id}`, `GET /Organizations/Events/Participants/{id}`, `GET/POST /Organizations/Profile`.
- **Policy:** `AppPolicies.RequireOrganizerOrAdmin`. Every query must scope to `ApplicationUser.OrganizationId`; administrators may see all.
- **Entities touched:** `Event` (create, update), `Organization` (profile), `Registration` (read participants).
- **Workflow:** create saves `Draft`; submit moves to `PendingApproval`; an organizer can edit only `Draft` or returned events. Only `AdminController` moves an event to `Approved`.
- **Validation:** end after start, deadline before start, capacity at least 1, map URL must be `https://`.
- **Done when:** an organizer creates an event, submits it, and it appears for the administrator but not on the public list; an organizer cannot see or edit another organization's events (covered by a test); and the participants page lists confirmed registrants with seats left.

---

## Admin

**Owner:** Charles (backend), Levy (views). **Status:** dashboard counts only.

`AdminController.Index` shows live counts and proves the administrator-only boundary. Moderation and account management belong here.

- **Routes:** `GET /Admin/Events/Pending`, `POST /Admin/Events/Approve/{id}`, `POST /Admin/Events/Return/{id}`, `GET /Admin/Organizations`, `POST /Admin/Organizations/Verify/{id}`, `GET /Admin/Users`, `POST /Admin/Users/SetRole`.
- **Policy:** `AppPolicies.RequireAdministrator` for every action. POSTs use `[ValidateAntiForgeryToken]`.
- **Entities touched:** `Event` (status), `Organization` (status), `ApplicationUser` and Identity roles.
- **Rules:** only `PendingApproval` events can be approved or returned; a returned event needs a reason shown to the organizer; only `Verified` organizations may submit events; an administrator cannot remove their own Administrator role.
- **Audit:** log who approved or returned what at Information level with the event id (no personal data).
- **Done when:** the core demo flow works end to end (organization publishes, admin approves, event appears in discovery), and a student or organizer posting to any admin action is denied (covered by tests).
