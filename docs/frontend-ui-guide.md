# Frontend & UI Guide

This guide documents how **Alex Berin (Frontend Lead)** implements the finalized UI concepts across every workspace (`Views/**/*.cshtml`, `wwwroot/css/`, `wwwroot/js/`, `Views/Shared/_Layout.cshtml`), and how **Levy Delos Reyes (Track A)** and **Charles Galano (Track B)** hand off minimal functional Razor views without needing a Node.js asset pipeline.

> [!NOTE]
> **UI concepts are already designed and owned by Alex Berin (Frontend Lead).** Alex owns all visual design implementation, typography, color tokens, and layout polish in `wwwroot/css/site.css`, `wwwroot/js/`, `Views/Shared/_Layout.cshtml`, and Stage 2 Razor views (`feat/ui-<feature>`). Backend developers must not edit `wwwroot/css/`, `wwwroot/js/`, or `_Layout.cshtml` or add custom styles to placeholder views.

## Local UI concept reference (context only)

The Frontend Lead may keep local UI concept reference files inside the gitignored `prototype/` directory at the repository root for **visual direction and context only** — not as a 1:1 content clone. To keep context small, the prototype is indexed in `prototype/README.md` and split by task (`prototype/01-shell-and-brand.jsx` for `FE-A1`, `prototype/02-events-and-details.jsx` for `FE-A2`, `prototype/03-auth-and-onboarding.jsx` for `FE-A3`, `prototype/04-student-workspace.jsx` for `FE-A4`, `prototype/05-org-and-admin.jsx` for `FE-A5`, `prototype/06-attendance-qr.jsx` for `FE-A6`, and `prototype/07-extras-not-in-mvp.jsx` as an out-of-scope mock archive).

Agents working on `FE-A1`–`FE-A6` may inspect the relevant `prototype/0X-*.jsx` slice if present locally for visual inspiration only, and must:

1. Never commit `prototype/` or introduce React or Node.js build tooling into the application.
2. Never wire unbacked mock features from the prototype (artificial loading skeletons, Announcements, Help Desk inbox, Forgot Password modal, or demo quick-login pills) that are outside [`feature-contracts.md`](feature-contracts.md). (The app-shell notification bell is now backed by `GET /live/notifications` and SSE `/live/stream`.)
3. Translate visual styling strictly into standard ASP.NET Core MVC Razor views, local Bootstrap 5 (`wwwroot/lib/`), `wwwroot/css/site.css`, and `wwwroot/js/site.js` while preserving every backend `@model`, `asp-action`, `asp-for`/`name`, `TempData` key, and integration test assertion.

## Backend-to-Frontend handoff contract

CCIScovery separates backend functionality from UI polish using a 2-stage handoff:

1. **Stage 1 — Backend functional views (Levy & Charles):**
   - Provide a minimal, unstyled `.cshtml` view using bare semantic HTML so controller actions and `WebApplicationFactory` integration tests run end to end.
   - Lock down the exact `@model` type, route targets (`asp-action` / `asp-controller`), form input names (`asp-for` / `name`), `[ValidateAntiForgeryToken]` antiforgery bindings, and standard `TempData` flash keys (`TempData["SuccessMessage"]`, `TempData["ErrorMessage"]`, `TempData["InfoMessage"]`).
2. **Stage 2 — Final UI implementation (Alex Berin):**
   - Replaces or styles the placeholder `.cshtml` views and shared assets in a dedicated `feat/ui-<feature>` PR using the finalized UI concepts (starting with `FE-A1` design system & `_Layout.cshtml`).
   - Preserves every backend `@model`, `asp-action`, `asp-for`/`name`, `TempData` key, and antiforgery binding so existing integration tests remain green.

## Layout and asset wiring

- **Bootstrap 5 & jQuery Validation** are bundled locally under `src/CCIScovery.Web/wwwroot/lib/`, so pages render offline and Visual Studio **F5** works with zero external build step.
- **Realtime shell & auth scripts**: `wwwroot/js/site.js` drives SSE live version sync and the app-shell notification bell (`GET /live/notifications` across Admin, Organization, and Student); `wwwroot/js/auth-register.js` enhances the 2-step Organization registration form and logo preview while preserving full non-JS form submission.
- **Global Razor defaults**: `src/CCIScovery.Web/Views/_ViewImports.cshtml` registers TagHelpers and shared namespaces (`Helpers`, `Models.Enums`, `Models.ViewModels`), while `Views/_ViewStart.cshtml` applies `Views/Shared/_Layout.cshtml` to every view under `Views/`.
- **View placement**: Place Razor views in `src/CCIScovery.Web/Views/<Controller>/<Action>.cshtml` (for example `Views/Registrations/Mine.cshtml`).

## Semantic CSS hooks (`wwwroot/css/site.css`)

Keep styling driven by semantic class names in `wwwroot/css/site.css` rather than inline styles so design updates remain centralized:

| Hook | Purpose |
| --- | --- |
| `--cci-primary`, `--cci-primary-dark`, `--cci-accent`, `--cci-surface` | Theme variables in `site.css` for navbar, buttons, links, card accents, and surfaces |
| `.event-card` | Discovery event card container and hover elevation |
| `.badge-org` | Organization short-code badge (`AWSCC`, `GDG`, `ASCII`, etc.) |
| `.seat-badge-open`, `.seat-badge-low`, `.seat-badge-full` | Seat availability status badges (`>5`, `1–5`, and `0` seats left) |

## Conventions for Razor views

1. **Always declare a strongly-typed `@model`** using the full namespace (for example `@model CCIScovery.Web.Models.ViewModels.EventListViewModel`).
2. **Format dates in Philippine time (`UTC+8`)** using `@PhilippineTime.ToLocal(utcDate)` and format enums using `@value.Label()` so `TechTalk` renders as `Tech Talk`.
3. **Wire client-side validation & antiforgery** on every form view via `@section Scripts { <partial name="_ValidationScriptsPartial" /> }` and ASP.NET Core `<form asp-action="...">` TagHelpers.
4. **Sanitize user-supplied URLs**: Render external links (such as `VenueMapUrl`) only after checking `Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps`, with `target="_blank" rel="noopener noreferrer"`.

## Accessibility & responsive checklist

- [ ] Every `<input>` and `<select>` has an explicit `<label for="...">` or `asp-for`
- [ ] One `<h1>` per page with logical `<h2>`/`<h3>` hierarchy
- [ ] Readable text contrast across the finalized palette (WCAG AA: `>= 4.5:1` for normal text)
- [ ] Keyboard focus order and mobile layout verified at `375px` viewport width before opening a PR
