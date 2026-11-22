# Attendance slice

**Owner:** Charles (backend), Levy (views), Charlotte (QA). **Status:** not started.

Shows a student their event-specific QR code and lets an organizer scan it to record attendance.

## Contract

- **Routes:** `GET /Attendance/Ticket/{registrationId}` (student), `GET /Attendance/Scan/{eventId}` and `POST /Attendance/CheckIn` (organizer).
- **Policies:** ticket uses `RequireStudent` and must verify the registration belongs to the signed-in user; scanning uses `RequireOrganizerOrAdmin` and must verify the organizer's `OrganizationId` owns the event (administrators may scan any event).
- **Entities touched:** `Registration` (read token, set `AttendanceStatus` and `CheckedInAtUtc`).
- **QR payload:** the opaque `CheckInToken` only. Do not put names, emails or ids in the code.
- **Rules:** token must exist, belong to this event, and have `Status = Confirmed`; a second scan of a `Present` registration returns "already checked in" and does not change the timestamp.
- **Rendering:** generate the QR image server side or with a small, vetted library and justify the dependency in an ADR.

## Done when

- A valid scan flips the registration to `Present` and records the time.
- A token from another event, a cancelled registration, or an unknown token is rejected with a clear message.
- A student cannot open another student's ticket.
- Integration tests cover each rule above.

See [the vertical slicing guide](../../../../docs/vertical-slicing-guide.md).
