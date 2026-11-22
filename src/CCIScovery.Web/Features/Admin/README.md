# Admin slice

**Owner:** Charles (backend), Levy (views). **Status:** dashboard counts only.

Today `AdminController.Index` shows live counts and proves the administrator-only boundary. Moderation and account management belong here.

## Contract to build

- **Routes:** `GET /Admin/Events/Pending`, `POST /Admin/Events/Approve/{id}`, `POST /Admin/Events/Return/{id}`, `GET /Admin/Organizations`, `POST /Admin/Organizations/Verify/{id}`, `GET /Admin/Users`, `POST /Admin/Users/SetRole`.
- **Policy:** `AppPolicies.RequireAdministrator` for every action. POSTs use `[ValidateAntiForgeryToken]`.
- **Entities touched:** `Event` (status), `Organization` (status), `ApplicationUser` and Identity roles.
- **Rules:** only `PendingApproval` events can be approved or returned; a returned event needs a reason shown to the organizer; only `Verified` organizations may submit events; an administrator cannot remove their own Administrator role.
- **Audit:** log who approved or returned what at Information level with the event id (no personal data).

## Done when

- The core demo flow works end to end: organization publishes, admin approves, event appears in discovery.
- A student or organizer posting to any admin action is denied (cover each action with a test).

See [the vertical slicing guide](../../../../docs/vertical-slicing-guide.md).
