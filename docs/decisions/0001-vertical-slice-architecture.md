# ADR 0001: Vertical Slice Architecture inside ASP.NET Core MVC

- **Status:** Superseded by [ADR 0004](0004-standard-mvc-folder-structure.md)
- **Date:** 2026-11-22
- **Deciders:** CCIScovery Team (AppDev Group, COMP 019)

## Context

CCIScovery is built by five students working in parallel across backend logic, frontend Razor views, DbContext/migrations, QA, and documentation over a 3.5-week schedule (November 22 – December 15, 2026). COMP 019 requires an ASP.NET Core MVC application structured cleanly around MVC and SOLID principles.

In a traditional horizontal MVC layout (`Controllers/`, `Services/`, `Repositories/`, `ViewModels/`, `Views/`), adding one feature forces contributors to edit five scattered folders and frequently creates Git merge conflicts in shared service classes.

## Decision

Organize application features by **vertical slice** under `src/CCIScovery.Web/Features/<FeatureName>/`:

- Each slice folder (`Auth`, `Events`, `Registrations`, `Bookmarks`, `Attendance`, `Organizations`, `Admin`) co-locates its MVC controller, query/command handlers, view models, and `.cshtml` views.
- Register `FeatureViewLocationExpander` (`IViewLocationExpander`) in `Program.cs` so Razor resolves `/Features/{1}/{0}.cshtml`, `/Features/{1}/Views/{0}.cshtml`, and `/Features/Shared/{0}.cshtml` before default view paths.
- Keep only genuinely cross-cutting persistence models in `Domain/` and technical plumbing (`AppDbContext`, configurations, migrations, options, security headers, logging) in `Infrastructure/`.
- Inject `AppDbContext` directly into focused slice query/command classes rather than introducing a generic `IRepository<T>` or MediatR abstraction.

## Alternatives considered

1. **Classic horizontal MVC + Repository/Unit-of-Work layers**: Rejected because EF Core `DbContext` already implements Unit of Work and Repository; wrapping it adds boilerplate pass-through interfaces without an actual alternate persistence backend and increases merge conflicts across teammates.
2. **Vertical slices with MediatR**: Rejected under the subtraction rule, since direct constructor injection of scoped query/command classes (for example `ListEventsQuery`, `EventDetailsQuery`) gives full testability with zero external dependency overhead.

## Consequences

- **Positive:** Teammates own isolated folders (`Features/Registrations/`, `Features/Bookmarks/`, `Features/Attendance/`, etc.), minimizing Git merge conflicts and keeping PR diffs focused on one user outcome.
- **Positive:** Every feature maps cleanly to MVC (Model/ViewModel, Razor View, MVC Controller) and Single Responsibility Principle for COMP 019 documentation.
- **Tradeoff:** New contributors must follow `Features/_ViewImports.cshtml` and `Features/_ViewStart.cshtml` conventions instead of putting views in a root `Views/` directory; documented in `docs/vertical-slicing-guide.md`.

## Verification

- `FeatureViewLocationExpanderTests` proves feature view resolution precedence.
- `EventDiscoveryTests` and `AuthAndRbacTests` exercise real Razor view rendering from `Features/Events/` and `Features/Auth/`.
