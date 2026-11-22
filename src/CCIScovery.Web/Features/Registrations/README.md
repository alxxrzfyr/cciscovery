# Registrations slice

**Owner:** Charles (backend), Levy (views). **Status:** not started.

Lets a signed-in student register for an approved event, see their registration status, and cancel.

## Contract

- **Routes:** `POST /Registrations/Create` (body: `eventId`), `POST /Registrations/Cancel/{id}`, `GET /Registrations/Mine`.
- **Policy:** `AppPolicies.RequireStudent` on every action. All POSTs use `[ValidateAntiForgeryToken]`.
- **Entities touched:** `Registration` (create, update status), `Event` (read capacity and deadline).
- **Rules, in this order:** the event is `Approved`; today is not past `RegistrationDeadlineUtc`; confirmed registrations are below `Capacity`; the student has no `Confirmed` registration for it. If the student has a `Cancelled` row for the same event, flip it back to `Confirmed` instead of inserting, because `(UserId, EventId)` is unique.
- **Seats:** compute with `EventCapacityCalculator`; do not duplicate the formula. Handle the last-seat race by catching `DbUpdateException` and re-checking the count.
- **Token:** generate `CheckInToken` with `RandomNumberGenerator`, hex encoded. Never reuse or derive it from the user id.

## Done when

- A student registers once, seats left drops by one on the Event Details page, and a second attempt shows a friendly message (not a 500).
- A cancelled registration frees its seat.
- A student cannot cancel someone else's registration.
- Integration tests under `tests/CCIScovery.Tests/Integration/` cover each rule above, and `Features/Events/Details.cshtml` swaps the disabled button for the real form.

See [the vertical slicing guide](../../../../docs/vertical-slicing-guide.md) for the step-by-step recipe.
