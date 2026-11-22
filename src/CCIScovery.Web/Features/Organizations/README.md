# Organizations slice

**Owner:** Charles (backend), Levy (views), Xander (UI/UX). **Status:** workspace entry point only.

Today `OrganizationsController.Manage` proves the role boundary (organization representatives and administrators only). The rest of the organizer experience belongs here.

## Contract to build

- **Routes:** `GET /Organizations/Manage` (exists), `GET/POST /Organizations/Events/Create`, `GET/POST /Organizations/Events/Edit/{id}`, `POST /Organizations/Events/Submit/{id}`, `GET /Organizations/Events/Participants/{id}`, `GET/POST /Organizations/Profile`.
- **Policy:** `AppPolicies.RequireOrganizerOrAdmin`. Every query must scope to `ApplicationUser.OrganizationId`; administrators may see all.
- **Entities touched:** `Event` (create, update), `Organization` (profile), `Registration` (read participants).
- **Workflow:** create saves `Draft`; submit moves to `PendingApproval`; an organizer can edit only `Draft` or returned events. Only the Admin slice moves an event to `Approved`.
- **Validation:** end after start, deadline before start, capacity at least 1, map URL must be `https://`.

## Done when

- An organizer creates an event, submits it, and it appears for the administrator but not on the public list.
- An organizer cannot see or edit another organization's events (cover with a test).
- The participants page lists confirmed registrants with seats left.

See [the vertical slicing guide](../../../../docs/vertical-slicing-guide.md).
