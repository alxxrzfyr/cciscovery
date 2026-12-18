# Frontend & UI Guide

> **At a Glance:** **Alex Berin (Frontend Lead)** owns all Razor views, shared partials, CSS, and vanilla JS under `src/CCIScovery.Web/`. All Stage 2 views (`FE-A1..A6`) are live on `dev`. Any UI polish must branch fresh from `dev` (`polish/<short-name>` or `fix/<short-name>`) and preserve every backend `@model`, `asp-action`, `asp-for`/`name`, `TempData` key, and antiforgery binding.

| Layer | Live Files (`src/CCIScovery.Web/`) | Role |
| --- | --- | --- |
| **Vendor Assets** | `wwwroot/lib/bootstrap/`, `wwwroot/lib/jquery/`, `wwwroot/lib/jquery-validation/`, `wwwroot/lib/jquery-validation-unobtrusive/` | Self-hosted Bootstrap 5 & unobtrusive validation (zero CDN dependencies for offline LocalDB demos) |
| **Stylesheets** | `wwwroot/css/site.css`, `events.css`, `app-shell.css`, `workspace.css`, `operations.css` | Modular plain CSS loaded conditionally in `Views/Shared/_Layout.cshtml` |
| **Scripts** | `wwwroot/js/site.js`, `auth-register.js`, `profile.js` | Vanilla JS (`defer`), CSP-safe (no inline `<script>` or `style=""`) |
| **Shared Partials** | `Views/Shared/_Layout.cshtml`, `_AppNavigation.cshtml`, `_AdminNavigation.cshtml`, `_PublicHeader.cshtml`, `_BrandMark.cshtml`, `_EventIcon.cshtml`, `_EventPoster.cshtml`, `_FlashToasts.cshtml`, `_Pagination.cshtml`, `_ProfileImage.cshtml`, `_AuthLoginShowcase.cshtml`, `_AuthRegisterShowcase.cshtml`, `_ValidationScriptsPartial.cshtml` | Unified app shell, navigation, SVG icons, generated/uploaded posters, toasts, and pagination |
| **Self-Hosted Media** | `wwwroot/fonts/` (`satoshi-variable.woff2`, `geist.woff2`, `instrument-serif-italic.woff2`), `wwwroot/img/` (`cciscovery-logo.svg`, `cciscovery-mark.svg`, `pup-campus.webp`, `orgs/*.webp`) | Offline-ready typography, brand marks, campus hero photo, and org visuals |

---

## Stylesheet Architecture (`wwwroot/css/`)

`Views/Shared/_Layout.cshtml` loads `bootstrap.min.css`, `site.css`, and `app-shell.css` on every page, and loads specialized stylesheets only where needed:

| Stylesheet | Loaded When | Owns |
| --- | --- | --- |
| `site.css` | Always | Core `:root` design tokens (`--cci-canvas`, `--cci-surface`, `--cci-surface-raised`, `--cci-primary`, `--cci-accent`, `--cci-text`, `--cci-border`), focus rings, `.cci-navbar`, `.cci-card`, `.btn-cci-gold`, `.cci-toast*`, `.cci-pass*` / `.cci-scan-*`, `.cci-info-*` / `.cci-faq-*`, `.cci-pager*`, and baseline `.event-card` / `.badge-org` / `.seat-badge-*` styles |
| `events.css` | `Events`, `Bookmarks`, `Registrations` (or `ViewData["NeedsEventsCss"] == true`) | Landing campus hero (`.cci-campus-hero`, `.cci-campus-field`), discovery search/filters/category pills (`.cci-discover*`, `.cci-sheet-finder`, `.cci-sheet-cats`), event cards (`.cci-board`, `.cci-board-card`, `.cci-board-status`, `.cci-event-poster`), and event details layout (`.cci-evd*`) |
| `app-shell.css` | Always | Signed-in sidebar & topbar shell (`.cci-shell-app`, `.cci-app`, `.cci-app-sidebar`, `.cci-app-nav`, `.cci-app-topbar`, `.cci-app-content`), public header, and split auth screens (`.cci-auth-shell`, `.cci-auth-visual`, `.cci-auth-content`) |
| `workspace.css` | Signed-in app shell (`useAppShell == true`) | Student desktop horizontal rail (`.cci-student-shell` at `>=992px`), notification bell dropdown (`.cci-notif*`), and shared profile editor (`.cci-profile`, `.cci-profile-grid`, `.cci-profile-picture`, `.cci-profile-form`) |

### Desktop scaling and content width

- `site.css` sets the root font size to `93.75%` and steps it up on large desktop viewports: `100%` from `1440px`, `106.25%` from `1680px`, `112.5%` from `2000px`, and `118.75%` from `2400px`. Browser zoom changes the CSS viewport width, so the interface stays balanced when zooming in or out. Mobile keeps `80%` below `768px`.
- Public pages widen Bootstrap's `main.container` to `min(100% - 3rem, 88rem)` from `1440px` and `104rem` from `2000px`. Discovery (`.cci-discover`), workspace content (`.cci-app-content`, centered), and the student board use matching caps (`88rem`/`92rem`, then `104rem`/`108rem`).
- Components use uniform neutral borders (`var(--cci-border)`) on every side; status is conveyed by badges, icons, and text rather than colored side stripes.
- The organizer scanner (`/Attendance/Scan/{id}`) uses a formal, structured layout: a divided scanner header, an uppercase status pill with a state dot, a softly lit camera stage with a framed placeholder icon, a separated toolbar, evenly spaced check-in code input, and aligned stat tiles with uppercase labels. Scanner behavior and routes are unchanged.
| `operations.css` | `Admin`, `Organizations`, `Attendance` | Operational panels, queues, and action rows (`.cci-admin-content`, `.cci-operations-panel`, `.cci-operations-head`, `.cci-operations-list`, `.cci-operations-row`, `.cci-operations-actions`) |

### Verified CSS Tokens & Semantic Hooks

Use semantic `.cci-*` classes and CSS custom properties rather than inline `style="..."` attributes:

| Hook / Token | Purpose |
| --- | --- |
| `--cci-canvas`, `--cci-sunken`, `--cci-surface`, `--cci-surface-raised`, `--cci-border` | Dark-first surfaces (`#121212`, `#171717`, `#2d2c2b`, `#484846`, `#403f3e`) |
| `--cci-brand-blue`, `--cci-primary`, `--cci-accent`, `--cci-accent-hover`, `--cci-text` | Brand palette (`#000370`, `#eaf1ff`, `#ffcc00`, `#ffd633`, `#faf9f6`) |
| `.cci-board`, `.cci-board-card`, `.cci-board-status[data-state]` | Discovery grid, event card, and availability state (`registered`, `open`, `low`, `closed`) |
| `.cci-evd`, `.cci-evd-twin`, `.cci-evd-sheet`, `.cci-evd-cta` | Event details two-column layout, schedule/venue metadata sheet, and primary CTA |
| `.cci-app`, `.cci-app-sidebar`, `.cci-app-topbar` | Signed-in navigation shell (`app-shell.css`) |
| `.cci-notif`, `.cci-notif-trigger`, `.cci-notif-panel` | Live notification bell and dropdown (`workspace.css`) |
| `.cci-operations-panel`, `.cci-operations-list`, `.cci-operations-row` | Admin moderation queues, organizer dashboards, and attendance operations |
| `.cci-toast-region`, `.cci-toast`, `.cci-toast-success` / `-error` / `-info` | `TempData` flash toast alerts rendered via `_FlashToasts.cshtml` |

---

## Vanilla JavaScript (`wwwroot/js/`)

| Script | Loaded In | Responsibilities & Data Hooks |
| --- | --- | --- |
| `site.js` | `_Layout.cshtml` (`defer`, all pages) | Accessible nav collapse/Escape handling, password show/hide (`[data-toggle-password]`), password strength rules (`[data-password-rules]`, `[data-password-match]`), student number formatting (`[data-format-student-number]`), QR ticket print (`[data-ticket-print]`) & token copy (`[data-copy-token]`), scan input autofocus (`[data-autofocus-scan]`), rate-limit countdown (`[data-retry-countdown]`), app-shell drawer (`[data-app-nav-toggle]`), navigation progress & double-submit guard (`[data-submitting]`, `[data-pending]`), toast dismiss/auto-dismiss (`[data-toast]`), poster drag-drop preview, SSE live sync (`/live/stream`), and notification bell (`GET /live/notifications`, `[data-notif-root]`) |
| `auth-register.js` | `Views/Auth/Register.cshtml`, `Views/Auth/RegisterOrganization.cshtml` | Highlights `.cci-password-group.is-active` during password entry, drives the progressive 2-step Organization registration wizard (`form[data-auth-wizard]`), and validates/previews org logo files (`[data-logo-input]`) while preserving full non-JS POST submission |
| `profile.js` | `Views/Profile/Index.cshtml`, `Views/Organizations/Profile.cshtml` | Validates PNG/JPG/WebP size (up to 5 MB) and MIME/extension on `[data-profile-picture]`, warns before discarding unsaved profile edits across separate save forms, and renders a local `URL.createObjectURL` preview |

---

## Conventions for Razor Views

1. **Preserve live contracts on polish:** Never rename or break `@model`, `asp-action`, `asp-controller`, `asp-for`/`name`, `[ValidateAntiForgeryToken]`, or `TempData` keys (`SuccessMessage`, `ErrorMessage`, `InfoMessage`) documented in [`feature-contracts.md`](feature-contracts.md).
2. **Always declare a strongly-typed `@model`** using the full namespace (for example `@model CCIScovery.Web.Models.ViewModels.EventListViewModel`).
3. **Format dates in Philippine time (`UTC+8`)** using `@PhilippineTime.ToLocal(utcDate)` and format enums using `@value.Label()` so `TechTalk` renders as `Tech Talk`.
4. **Use inline SVG partials for icons:** Use `<partial name="_EventIcon" model='@("calendar")' />` or self-hosted SVGs under `wwwroot/img/` with `aria-hidden="true" focusable="false"` on decorative icons. Never add external icon CDNs or `npm` packages.
5. **Wire client-side validation & antiforgery** on every form view via `@section Scripts { <partial name="_ValidationScriptsPartial" /> }` and ASP.NET Core `<form asp-action="...">` TagHelpers.
6. **Sanitize user-supplied URLs:** Render external links (such as `VenueMapUrl`) only after checking `Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps`, with `target="_blank" rel="noopener noreferrer"`.

---

## Accessibility & Responsive Checklist

- [ ] Every `<input>` and `<select>` has an explicit `<label for="...">` or `asp-for`
- [ ] One `<h1>` per page with logical `<h2>`/`<h3>` hierarchy
- [ ] Readable text contrast across the dark palette (WCAG AA: `>= 4.5:1` for normal text)
- [ ] Visible `:focus-visible` indicator and clean keyboard focus order
- [ ] Mobile layout verified at `375px` viewport width before opening a PR

---

## Historical Context: 2-Stage Delivery & Prototype Archive

> [!NOTE]
> Core Stage 1 (Backend Tracks A & B) and Stage 2 (`FE-A1..A6`) delivery is **complete and merged into `dev`**. Do **not** create `feat/ui-*` branches or revert views to unstyled HTML; use `polish/<short-name>` or `fix/<short-name>` off `dev` for new UI changes.

- **Historical 2-stage handoff:** During core implementation, Levy Delos Reyes and Charles Galano delivered minimal unstyled `.cshtml` placeholders locking `@model`, routes, form names, and `TempData` keys, and Alex Berin replaced them in Stage 2 (`FE-A1..A6`) with the finalized dark-first UI while keeping all 270 NUnit tests green.
- **Local `prototype/` reference (gitignored):** Any local JSX reference files inside `prototype/` (`01-shell-and-brand.jsx` through `07-extras-not-in-mvp.jsx`) are visual direction only. Never commit `prototype/`, introduce React/Node build tooling into `src/`, or wire unbacked mock features outside [`feature-contracts.md`](feature-contracts.md).
