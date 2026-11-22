# Frontend & UI Guide

This guide helps Levy (Frontend), Xander (Documentation & UI/UX), and Charlotte (UI/UX & QA) build consistent, responsive, accessible Razor views across all CCIScovery vertical slices without needing a Node.js asset pipeline.

> [!NOTE]
> **No color palette or font family is finalized yet.** The starter variables in `wwwroot/css/site.css` (`--cci-primary`, `--cci-primary-dark`, `--cci-accent`, `--cci-surface`) are temporary placeholders purely to keep the tracer-bullet pages legible. Replace them and add typography in `wwwroot/css/site.css` (and `Features/Shared/_Layout.cshtml`) once wireframes and branding decisions are settled.

## Layout and asset wiring

- **Bootstrap 5 & jQuery Validation** are bundled locally under `src/CCIScovery.Web/wwwroot/lib/`, so pages render offline and Visual Studio **F5** works with zero external build step.
- **Global Razor defaults**: `src/CCIScovery.Web/Features/_ViewImports.cshtml` registers TagHelpers and shared namespaces (`Domain.Enums`, `Infrastructure.Display`, `Infrastructure.Time`), while `Features/_ViewStart.cshtml` applies `Features/Shared/_Layout.cshtml` to every view under `Features/`.
- **Slice view placement**: Put views directly beside their controller (for example `Features/Registrations/Mine.cshtml`). Never create a root `Views/` folder.

## Semantic CSS hooks (`wwwroot/css/site.css`)

Keep styling driven by semantic class names rather than inline styles so changing the palette or font later requires editing only `site.css`:

| Hook | Purpose |
| --- | --- |
| `--cci-primary`, `--cci-primary-dark`, `--cci-accent`, `--cci-surface` | Starter theme variables for navbar, buttons, links, card accents, and background (safe to restyle anytime) |
| `.event-card` | Discovery event card container and hover elevation |
| `.badge-org` | Organization short-code badge (`AWSCC`, `GDG`, `ASCII`, etc.) |
| `.seat-badge-open`, `.seat-badge-low`, `.seat-badge-full` | Seat availability status badges (`>5`, `1–5`, and `0` seats left) |

## Conventions for Razor views

1. **Always declare a strongly-typed `@model`** using the full namespace (for example `@model CCIScovery.Web.Features.Events.EventListViewModel`).
2. **Format dates in Philippine time (`UTC+8`)** using `@PhilippineTime.ToLocal(utcDate)` and format enums using `@value.Label()` so `TechTalk` renders as `Tech Talk`.
3. **Wire client-side validation & antiforgery** on every form view via `@section Scripts { <partial name="_ValidationScriptsPartial" /> }` and ASP.NET Core `<form asp-action="...">` TagHelpers.
4. **Sanitize user-supplied URLs**: Render external links (such as `VenueMapUrl`) only after checking `Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps`, with `target="_blank" rel="noopener noreferrer"`.

## Accessibility & responsive checklist

- [ ] Every `<input>` and `<select>` has an explicit `<label for="...">` or `asp-for`
- [ ] One `<h1>` per page with logical `<h2>`/`<h3>` hierarchy
- [ ] Readable text contrast once the final palette is chosen (WCAG AA: `>= 4.5:1` for normal text)
- [ ] Keyboard focus order and mobile layout verified at `375px` viewport width before opening a PR
