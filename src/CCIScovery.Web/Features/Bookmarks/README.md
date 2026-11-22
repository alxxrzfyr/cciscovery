# Bookmarks slice

**Owner:** Charles (backend), Levy (views). **Status:** not started.

Lets a signed-in student save events and see a personal schedule of bookmarked and registered events.

## Contract

- **Routes:** `POST /Bookmarks/Toggle` (body: `eventId`), `GET /Bookmarks/Mine`, `GET /Schedule`.
- **Policy:** `AppPolicies.RequireStudent`. POSTs use `[ValidateAntiForgeryToken]`.
- **Entities touched:** `Bookmark` (create, delete), `Registration` (read, for the schedule), `Event` (read).
- **Rules:** only `Approved` events can be bookmarked; toggling twice removes the bookmark; `(UserId, EventId)` is unique, so treat a unique violation as "already bookmarked".
- **Schedule:** merge bookmarked and `Confirmed` registered events, order by `StartDateUtc`, and flag overlapping times (the conflict warning enhancement).

## Done when

- A student can bookmark and unbookmark from the event card and the details page.
- `/Schedule` lists upcoming bookmarked and registered events in date order.
- Another student's bookmarks are never visible.
- Integration tests cover toggle on, toggle off, a pending event rejected, and anonymous access redirected to login.

See [the vertical slicing guide](../../../../docs/vertical-slicing-guide.md).
