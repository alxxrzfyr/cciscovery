<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="src/CCIScovery.Web/wwwroot/img/cciscovery-mark.svg">
  <source media="(prefers-color-scheme: light)" srcset="docs/assets/cciscovery-mark-light.svg">
  <img alt="CCIScovery logo" src="docs/assets/cciscovery-mark-light.svg" width="84" height="84">
</picture>

# CCIScovery

**Centralized technology event discovery and management for PUP CCIS (Main Campus).**

[Live app](https://cciscovery.azurewebsites.net) · [Overview](#overview) · [Features](#features) · [How it works](#how-it-works) · [Architecture](#architecture) · [Tech Stack](#tech-stack) · [Quick Start](#quick-start) · [Documentation](#documentation)

[![Live on Azure](https://img.shields.io/badge/Live-Azure_App_Service-1E3A8A?style=flat-square&labelColor=171717)](https://cciscovery.azurewebsites.net)
[![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET_Core_MVC-.NET_10_LTS-000370?style=flat-square&labelColor=171717&logo=dotnet&logoColor=EAF1FF)](#tech-stack)
[![SQL Server](https://img.shields.io/badge/SQL_Server-EF_Core_10-274864?style=flat-square&labelColor=171717)](docs/database-schema.md)
[![License: MIT](https://img.shields.io/badge/License-MIT-FFCC00?style=flat-square&labelColor=171717)](LICENSE)

</div>

<br>

## Overview

CCIScovery is a centralized web platform for technology events at the College of Computer and Information Sciences (CCIS), Polytechnic University of the Philippines (Main Campus). The platform connects three user roles in one ASP.NET Core MVC application: **Students**, **CCIS Organizations**, and **Administrators**.

Students discover approved campus events, reserve seats, manage a personal schedule, and present QR attendance tickets. Student organizations register their groups, draft events, submit listings for review, and scan participant QR codes. Administrators verify organizations, review event submissions before publication, and control user roles.

<br>

## Features

### Student workspace

- **Event discovery and filtering:** Students browse approved campus technology events and filter results by organization, category, delivery mode (`OnSite`, `Online`, or `Hybrid`), date range, or keyword. Each event displays live remaining seats, schedule details, venue or online link information, and a link to the host organization feed.
- **Seat registration and cancellation:** Students register for open events or cancel confirmed seats at any time. The platform recalculates remaining capacity immediately and prevents duplicate registrations.
- **Bookmarks and conflict-checked schedule:** Students bookmark events for later review and view registered and bookmarked activities on one personal schedule. The schedule automatically highlights overlapping event times.
- **Student profile and QR check-in ticket:** Students update their profile information and optional avatar. Each confirmed registration produces a unique, opaque QR ticket that contains no personal data.

### Organization workspace

- **Organization self-registration and public feed:** Student technology groups register an organization account with an optional logo. After verification, each organization receives a public profile page that displays its approved events.
- **Event authoring and submission:** Verified organizations create draft events, upload optional event posters, edit details, and submit events for administrator review.
- **Participant roster and QR scanner:** Organizers monitor confirmed participant lists and remaining seat counts. On event day, organizers scan student QR tickets with the device webcam or type the 6-character check-in code to mark attendance `Present` in real time. Check-in stays open until `5 minutes` after the event ends, and organizers can close or reopen it manually.
- **Responsive desktop layout:** Page content scales with the viewport on large desktop screens and stays centered and balanced across browser zoom levels, with uniform neutral borders on cards and panels.

### Administrator workspace

- **Organization verification:** Administrators review pending organization applications and approve (`Verified`) or reject (`Suspended`) each group. Only verified organizations appear in public discovery filters and submit events.
- **Event moderation queue:** Administrators inspect submitted events (`PendingApproval`) and either approve them for public discovery (`Approved`) or return them for revision (`Rejected`).
- **Role management:** Administrators view platform accounts and assign roles. Built-in rules stop administrators from removing their own access or demoting the last active administrator.

### Real-time updates and notifications

- **Server-Sent Events synchronization:** The server streams live change signals through `/live/stream`. Open workspaces update seat counts, approval states, and rosters without manual page refreshes.
- **Role-scoped notifications:** Authenticated users receive live alerts through `/live/notifications` in the application header. Each alert contains zero personal data and reflects pending reviews, approval decisions, or registration updates for the active role.

<br>

## How it works

CCIScovery separates two client experiences (**Students** and **Organizations**) through one **Administrator** moderation gate. ASP.NET Core Identity roles (`Student`, `Organization`, and `Administrator`) and authorization policies (`RequireStudent`, `RequireOrganization`, and `RequireAdministrator`) control access to every route and action, while Server-Sent Events (`/live/stream`) synchronize workspace updates in real time.

```mermaid
flowchart TD
    subgraph OrgOnboarding["1. Organization Onboarding & Verification"]
        OrgReg["Organization: Self-registers via /Auth/RegisterOrganization (Pending)"]
        AdminOrgReview{"Administrator: Reviews organization"}
        OrgSuspended["Organization: Access restricted (Suspended)"]
        OrgVerified["Organization: Verified workspace unlocked (Verified)"]

        OrgReg -->|"Queued on /Admin/Organizations"| AdminOrgReview
        AdminOrgReview -->|"Reject / Suspend"| OrgSuspended
        AdminOrgReview -->|"Verify"| OrgVerified
    end

    subgraph EventModeration["2. Event Authoring & Moderation Gate"]
        OrgDraft["Organization: Creates event (Draft)"]
        OrgSubmit["Organization: Submits listing (PendingApproval)"]
        AdminEventReview{"Administrator: Reviews submission"}
        EventRejected["Event returned for revision (Rejected)"]
        EventApproved["Event published to public feed (Approved)"]

        OrgDraft -->|"Submits for review"| OrgSubmit
        OrgSubmit -->|"Enters moderation queue"| AdminEventReview
        AdminEventReview -->|"Return"| EventRejected
        EventRejected -->|"Edits & resubmits"| OrgSubmit
        AdminEventReview -->|"Approve"| EventApproved
    end

    subgraph StudentAttendance["3. Public Discovery, Registration & QR Check-In"]
        Discovery["Public Discovery: Approved events only (Unapproved return 404)"]
        StudentSchedule["Student: Bookmarks on conflict-checked schedule"]
        StudentRegister["Student: Registers seat & receives opaque QR ticket (Confirmed)"]
        EventDayScan["Organization: Scans QR ticket on event day (Present)"]

        Discovery -->|"Saves to /Schedule"| StudentSchedule
        Discovery -->|"Reserves open seat"| StudentRegister
        StudentSchedule -->|"Registers from schedule"| StudentRegister
        StudentRegister -->|"Presents CheckInToken"| EventDayScan
    end

    subgraph LiveSync["4. Real-Time Synchronization (Zero PII)"]
        SseStream["LiveController: Streams SSE state signals (/live/stream)"]
        RoleAlerts["Header Bell: Delivers role-scoped alerts (/live/notifications)"]

        SseStream -->|"Refreshes badges & toasts"| RoleAlerts
    end

    OrgVerified -->|"Creates draft"| OrgDraft
    EventApproved -->|"Visible on /, /Events, and organization feed"| Discovery
    AdminOrgReview -.->|"Updates workspace version"| SseStream
    AdminEventReview -.->|"Updates discovery & queue"| SseStream
    StudentRegister -.->|"Updates remaining seats"| SseStream
    EventDayScan -.->|"Updates attendance roster"| SseStream
```

| Role | Primary workspace | Authorized actions |
| --- | --- | --- |
| **Student** (Client) | `/`, `/Events`, `/Schedule`, `/Registrations/Mine`, `/Profile` | Discover approved events, bookmark listings, register or cancel seats, and display QR attendance tickets. |
| **Organization** (Client) | `/Organizations/Manage`, `/Organizations/{id}`, `/Attendance/Scan/{eventId}` | Manage verified organization profiles, draft and submit events, monitor participants, and scan QR tickets. |
| **Administrator** (Moderation) | `/Admin`, `/Admin/Organizations`, `/Admin/Events/*`, `/Admin/Users` | Verify or suspend organizations, approve or return event submissions, and manage user roles. |

> [!IMPORTANT]
> Organizations never publish events directly to students. Every new event starts in `Draft`, moves to `PendingApproval` after submission, and returns `404 Not Found` on public routes until an `Administrator` sets its status to `Approved`.

<br>

## Architecture

CCIScovery runs as one deployable **ASP.NET Core MVC** application (`src/CCIScovery.Web/`). The codebase follows standard MVC conventions with zero separate API gateway, mediator wrapper layer, or Node.js frontend build step.

```mermaid
flowchart TD
    subgraph ClientEdge["1. Client & Host Edge"]
        Browser["Client Browser — Razor Views, Bootstrap 5, Vanilla JS SSE"]
        Host["Host — Azure App Service HTTPS / Local Kestrel"]

        Browser -->|"HTTPS + SSE (/live/stream)"| Host
    end

    subgraph SecurityPipeline["2. Security & Identity Pipeline"]
        EdgeSec["ForwardedHeaders & SecurityHeadersMiddleware — Strict CSP, HSTS, Response Compression"]
        IdentitySec["Identity, Policies & RateLimiter — Cookie Auth, 5-Attempt Lockout, Role Policies, ValidateAntiForgeryToken"]

        EdgeSec -->|"Authenticates, authorizes & rate-limits"| IdentitySec
    end

    subgraph ApplicationLayer["3. Application Layer (src/CCIScovery.Web)"]
        Controllers["11 Sealed MVC Controllers — Events, Auth, Registrations, Bookmarks, Attendance, Organizations, Admin, Profile, Live, Info, Error"]
        LiveTracker["LiveUpdateTracker & OutputCache — Role Scopes, SSE Signals, Anonymous Discovery Cache"]
        HealthEndpoint["GET /health — CachedDatabaseHealthCheck & HealthResponseWriter"]

        Controllers <-->|"Pulses & waits on state"| LiveTracker
    end

    subgraph PersistenceObs["4. Data, Uploads & Observability"]
        EfCore["AppDbContext — EF Core 10 Code-First + SQL Retry"]
        SqlDb["Azure SQL Database / LocalDB — 5 Core Tables: AspNetUsers, Organizations, Events, Registrations, Bookmarks"]
        BlobStore["PosterStorage & ProfileImages -> BlobUploadStore — 48 MB Cache + ETag / 304 Validation"]
        UploadStorage["Azure Blob Storage (LRS Hot, private uploads) / Local Disk Fallback"]
        Serilog["Serilog — Console / Azure Monitor & 14-Day Rolling logs/ (Local)"]

        EfCore -->|"T-SQL + constraints"| SqlDb
        BlobStore -->|"Streams or falls back"| UploadStorage
    end

    Host -->|"TLS-terminated HTTP"| EdgeSec
    IdentitySec -->|"Authorized route dispatch"| Controllers
    IdentitySec -->|"Rate-limited health probe"| HealthEndpoint
    HealthEndpoint -->|"10s cached CanConnectAsync"| EfCore
    Controllers -->|"AsNoTracking reads & writes"| EfCore
    Controllers -->|"Posters, logos & avatars"| BlobStore
    Controllers -->|"Structured request & audit logs"| Serilog
```

| Folder | Responsibility |
| --- | --- |
| `Controllers/` | Runs 11 `sealed` MVC controllers, enforces role policies and `[ValidateAntiForgeryToken]`, queries `AppDbContext`, and streams SSE updates. |
| `Models/` | Defines domain entities, status enums (`AppRoles`, `AppPolicies`, `EventStatus`, `OrganizationStatus`), and `sealed` ViewModels. |
| `Views/` | Renders server-side Razor `.cshtml` templates and the shared responsive shell (`Views/Shared/_Layout.cshtml`). |
| `Data/` | Contains `AppDbContext`, SQL Server Code-First migrations, `DatabaseInitializer`, and `DemoDataSeeder`. |
| `Helpers/` | Provides pure domain calculators (`EventCapacityCalculator`, `ScheduleConflictDetector`), `BlobUploadStore`, `PosterStorage`, `ProfileImages`, `LiveUpdateTracker`, `SecurityHeadersMiddleware`, `CachedDatabaseHealthCheck`, and `HealthResponseWriter`. |

- **Five-table relational schema:** Entity Framework Core 10 enforces data integrity directly in SQL Server across five core tables (`AspNetUsers`, `Organizations`, `Events`, `Registrations`, and `Bookmarks`). Database constraints enforce unique `(UserId, EventId)` registrations and bookmarks, unique QR `CheckInToken` values, and unique organization short codes.
- **Dual-mode upload storage:** `PosterStorage` and `ProfileImages` wrap `BlobUploadStore` to store event posters, organization logos, and student avatars in a private **Azure Blob Storage** container (`uploads`, Free Tier LRS Hot). `BlobUploadStore` keeps a 48 MB in-memory cache, while runtime file endpoints validate `ETag`/`304` headers and `PosterStorage`/`ProfileImages` fall back automatically to local disk (`wwwroot/uploads/posters` and `App_Data/profiles`) when no Blob connection string exists ([ADR 0005](docs/decisions/0005-azure-blob-storage-for-uploads.md)).
- **Security and diagnostics:** Cookie-based Identity authentication enforces 5-attempt account lockout and `[ValidateAntiForgeryToken]` on every state-changing `POST` action. `SecurityHeadersMiddleware` emits strict Content-Security-Policy and browser security headers. `GET /health` tests database connectivity (`CachedDatabaseHealthCheck`), and Serilog writes structured console logs (streamed to Azure Monitor on App Service) alongside 14-day rolling files in `logs/` locally.

Read [`docs/architecture.md`](docs/architecture.md) and [`docs/decisions/README.md`](docs/decisions/README.md) for boundary rules, state lifecycles, and Architecture Decision Records.

<br>

## Tech Stack

| Layer | Technology | Role |
| --- | --- | --- |
| Web framework | ASP.NET Core MVC (.NET 10 LTS, C# 14) | Runs server-rendered Razor views, routing, antiforgery checks, and MVC controllers with nullable reference checks enabled |
| Database and ORM | SQL Server (Azure SQL / LocalDB) and Entity Framework Core 10 | Manages Code-First migrations (`dotnet-ef`), SQL projections, relational constraints, and cloud-to-local parity |
| Upload storage | Azure Blob Storage (`Azure.Storage.Blobs`) and Local Disk | Streams private container images (`uploads`, LRS Hot) with a 48 MB cache and automatic offline fallback |
| Authentication and security | ASP.NET Core Identity and `SecurityHeadersMiddleware` | Enforces cookie authentication, 5-attempt lockout, role policies, antiforgery tokens, and strict CSP headers |
| Frontend interface | Razor, Bootstrap 5, Vanilla JavaScript (SSE), and self-hosted SVGs | Renders a dark-first responsive interface with real-time Server-Sent Events and no Node.js build step |
| Hosting and CI/CD | Azure App Service and GitHub Actions | Provides managed HTTPS cloud hosting, SHA-pinned verification workflows, automated `prod` deployments, and post-deploy smoke checks |
| Logging and diagnostics | Serilog (`Serilog.AspNetCore`) and EF Core Health Checks | Writes structured console logs (Azure Monitor in cloud, 14-day rolling `logs/` locally) and exposes SQL readiness checks at `GET /health` |
| Linting and formatting | Roslyn Analyzers (`latest-recommended`, `/warnaserror`), CSharpier `1.4.1`, and `verify-docs.mjs` | Enforces zero-warning static analysis, `.editorconfig` rules, consistent C# formatting, locked Central Package Management, and Markdown integrity |
| Testing | NUnit 4, `NUnit3TestAdapter`, `WebApplicationFactory`, EF Core SQLite, and Coverlet | Runs 311 automated tests (62 Arrange-Act-Assert unit tests and 249 real-HTTP in-process integration tests) alongside NuGet vulnerability checks in CI |

<br>

## Quick Start

### Cloud deployment on Azure

Open the live application at **[cciscovery.azurewebsites.net](https://cciscovery.azurewebsites.net)**. The production deployment runs on **Azure App Service** with **Azure SQL Database** and **Azure Blob Storage**, and GitHub Actions deploys updates automatically from the `prod` branch.

To configure your own Azure instance, follow the step-by-step guide in [`docs/azure-deployment.md`](docs/azure-deployment.md). The guide covers Azure SQL Free offer setup, Azure Blob Storage Free Tier (Standard LRS Hot) configuration, and environment variables.

### Local setup on Windows

Run CCIScovery offline on Windows with SQL Server LocalDB and seeded sample data. Local execution requires no cloud account, no external API keys, and no Node.js build tools.

**Prerequisites:** Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`10.0.100` or newer, pinned in `global.json`), Microsoft SQL Server LocalDB (`MSSQLLocalDB`), and Git (`2.40` or newer).

Run the commands below from the repository root (`cciscovery/`):

```powershell
# 1. Restore local .NET CLI tools (dotnet-ef and csharpier)
dotnet tool restore

# 2. Create and start SQL Server LocalDB
sqllocaldb create MSSQLLocalDB
sqllocaldb start MSSQLLocalDB

# 3. Apply EF Core migrations to create CCIScoveryDb
dotnet ef database update --project src/CCIScovery.Web

# 4. Start the application in Development mode
dotnet run --project src/CCIScovery.Web
```

Open `http://localhost:5233` (or `https://localhost:7240`) in a web browser. The home page displays seeded PUP CCIS events with live remaining seat counts. Open `http://localhost:5233/health` to confirm an HTTP `200` JSON response with `"status": "Healthy"`. Daily application logs appear in `logs/`.

<details>
<summary>Local demo accounts (Development only)</summary>

The application seeds these accounts only when `ASPNETCORE_ENVIRONMENT=Development` and `Database:SeedDemoData=true`. Both auto-migration and demo seeding default to `false` in `appsettings.json`, and the application refuses demo seeding in `Production`.

| Role | Email | Password | Starting workspace |
| --- | --- | --- | --- |
| **Administrator** | `admin@cciscovery.local` | `Admin@123!` | `/Admin` |
| **Organization** | `org.awscc@cciscovery.local` | `OrgRep@123!` | `/Organizations/Manage` |
| **Student** | `student@cciscovery.local` | `Student@123!` | `/` and `/Schedule` |

</details>

<details>
<summary>Optional development setup and contributor checks</summary>

- **Visual Studio:** Open `CCIScovery.sln` in Visual Studio 2022 or 2026. Set `CCIScovery.Web` as the startup project and press **F5**. `appsettings.Development.json` runs pending LocalDB migrations and idempotent seeding on startup.
- **Local configuration overrides:** Copy [`src/CCIScovery.Web/appsettings.Example.json`](src/CCIScovery.Web/appsettings.Example.json) to `src/CCIScovery.Web/appsettings.Local.json` (gitignored). Use this local file to override `ConnectionStrings:DefaultConnection`, `Logging:FileDirectory`, or optional `Uploads:BlobConnectionString` without changing tracked files.
- **Verification commands:** Run the commands below from `cciscovery/`. Node.js 22 or newer is optional and is necessary only for `verify-docs.mjs`.

```powershell
dotnet csharpier check .
dotnet build CCIScovery.sln --configuration Release /warnaserror
dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
node scripts/verify-docs.mjs
```

- **Branching and pull requests:** Use `dev` as the integration branch and `prod` as the protected release branch. Read [`CONTRIBUTING.md`](CONTRIBUTING.md) and [`docs/git-and-pr-guide.md`](docs/git-and-pr-guide.md) for branch naming rules and the pull request checklist.

</details>

<br>

## Team

The PUP CCIS AppDev Group developed CCIScovery for **COMP 019 (Applications Development and Emerging Technologies)**:

| Name | Role | Contributions |
| --- | --- | --- |
| **Alex Berin** | Project Coordinator & Frontend Lead | Razor UI and design system, shared application shell, CI/CD pipelines, pull request reviews, and release coordination |
| **Levy Delos Reyes** | Backend Developer (Track A) | Student registrations, bookmarks, conflict-checked personal schedule, and QR attendance logic |
| **Charles Galano** | Backend Developer (Track B & Cloud/Database) | Organization and administrator workspaces, SQL Server schema evolution, and Azure SQL and App Service setup |
| **Xander Rodriguez** | Business Analyst & Documentation Lead | Requirements documentation, user stories, narrative alignment, and COMP 019 final report |
| **Charlotte Almieda** | QA Tester & Usability | Finals verification matrix, student usability testing, and defect reports recorded in the QA test plan |

<br>

## Documentation

- [Documentation hub](docs/README.md) provides the complete index of engineering, interface, workflow, and course guides.
- [Architecture](docs/architecture.md) describes MVC boundaries, state lifecycles, security controls, and [Architecture Decision Records](docs/decisions/README.md).
- [Azure deployment and fallback](docs/azure-deployment.md) explains Azure App Service, Azure SQL Database, Azure Blob Storage Free Tier, and LocalDB fallback procedures.
- [Database schema](docs/database-schema.md) defines the 5-table Entity-Relationship Diagram (ERD), unique constraints, foreign-key delete rules, and development seed data.
- [Feature contracts](docs/feature-contracts.md) lists live MVC routes, ViewModels, `POST` inputs, and `TempData` keys across every workspace.
- [Runbook](docs/runbook.md) documents local setup, EF Core migrations, troubleshooting, and database recovery steps.
- [QA test plan](docs/qa-test-plan.md) and [COMP 019 mapping](docs/comp019-mapping.md) cover the Finals verification matrix, usability test script, and academic concept mapping.
- [Changelog](CHANGELOG.md) records project milestones and notable releases.

<br>

## License

CCIScovery is released under the [MIT License](LICENSE). Copyright (c) 2026 CCIScovery Team (BSCS 2-4 (26-27), COMP 019).

**Non-Affiliation and Trademark Notice:** All student organization names, community brands, logos, and marks shown in CCIScovery remain the property of their respective owners. CCIScovery displays these names and marks solely for educational and illustrative purposes. CCIScovery is an independent academic project and has no official affiliation with, endorsement from, or sponsorship by any listed organization or parent brand.
