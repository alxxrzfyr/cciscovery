# Features (Vertical Slices)

Every user-facing capability in CCIScovery lives in its own folder here. Each slice owns its controller, query or command handlers, view models, and Razor `.cshtml` views. `FeatureViewLocationExpander` automatically resolves `/Features/{Controller}/{Action}.cshtml` and `/Features/Shared/{View}.cshtml`.

## Slice status

| Slice | Status | Entry routes | Owners | Contract |
| --- | --- | --- | --- | --- |
| `Events/` | **Live (tracer bullet)** | `GET /`, `GET /Events`, `GET /Events/Details/{id}` | Scaffold baseline | `EventsController.cs`, `ListEventsQuery.cs`, `EventDetailsQuery.cs` |
| `Auth/` | **Live** | `GET/POST /Auth/Login`, `/Auth/Register`, `POST /Auth/Logout`, `GET /Auth/AccessDenied` | Scaffold baseline | `AuthController.cs` |
| `Registrations/` | Ready to build | `POST /Registrations/Create`, `POST /Registrations/Cancel/{id}`, `GET /Registrations/Mine` | Charles, Levy | [`Registrations/README.md`](Registrations/README.md) |
| `Bookmarks/` | Ready to build | `POST /Bookmarks/Toggle`, `GET /Bookmarks/Mine`, `GET /Schedule` | Charles, Levy | [`Bookmarks/README.md`](Bookmarks/README.md) |
| `Attendance/` | Ready to build | `GET /Attendance/Ticket/{registrationId}`, `GET /Attendance/Scan/{eventId}`, `POST /Attendance/CheckIn` | Charles, Levy, Charlotte | [`Attendance/README.md`](Attendance/README.md) |
| `Organizations/` | Entry stub live | `GET /Organizations/Manage` (+ CRUD routes to add) | Charles, Levy, Xander | [`Organizations/README.md`](Organizations/README.md) |
| `Admin/` | Dashboard counts live | `GET /Admin` (+ approval/verification routes to add) | Charles, Levy | [`Admin/README.md`](Admin/README.md) |
| `Shared/` | **Live** | `_Layout.cshtml`, `Error.cshtml`, `_ValidationScriptsPartial.cshtml` | Levy | `ErrorController.cs` |

Before creating or editing a slice, read [`docs/vertical-slicing-guide.md`](../../../docs/vertical-slicing-guide.md) and [`docs/frontend-ui-guide.md`](../../../docs/frontend-ui-guide.md).
