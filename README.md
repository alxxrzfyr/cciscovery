<div align="center">

# CCIScovery

**Centralized technology event discovery and management for PUP CCIS (Main Campus).**

CCIScovery connects two client experiences (**Students** discovering and registering for campus tech activities, and **CCIS Organizations** publishing and managing their events) through an **Administrator** moderation workflow in one ASP.NET Core MVC platform.

[Quick Start](#quick-start) · [Roles and workflow](#roles-and-workflow) · [Features](#features) · [Branching and pull requests](#branching-and-pull-requests) · [Documentation](docs/README.md)

[![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET_Core_MVC-.NET_10_LTS-512BD4?style=flat&logo=dotnet&logoColor=white)](#tech-stack)
[![SQL Server](https://img.shields.io/badge/SQL_Server-EF_Core_10-CC2927?style=flat)](docs/database-schema.md)
[![Bootstrap 5](https://img.shields.io/badge/Bootstrap-5-7952B3?style=flat&logo=bootstrap&logoColor=white)](#tech-stack)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

</div>

<br>

## Quick Start

Run CCIScovery locally on Windows with Microsoft SQL Server LocalDB and seeded demo data. No external API keys, Node.js asset watchers, or cloud accounts are required.

### Prerequisites

- **.NET 10 SDK** (`10.0.100` or newer `10.0.x`, pinned in `global.json`)
- **Microsoft SQL Server LocalDB** (`MSSQLLocalDB`) or another SQL Server instance
- **Git** (`2.40+`)
- **Node.js 22+** (optional; only needed to run `node scripts/verify-docs.mjs`)

### Setup and run

From the repository root (`cciscovery/`):

```powershell
# 1. Restore local .NET CLI tools (dotnet-ef and csharpier from dotnet-tools.json)
dotnet tool restore

# 2. Create and start SQL Server LocalDB
sqllocaldb create MSSQLLocalDB
sqllocaldb start MSSQLLocalDB

# 3. Apply EF Core Code-First migrations to create CCIScoveryDb
dotnet ef database update --project src/CCIScovery.Web

# 4. Run the web application in Development mode
dotnet run --project src/CCIScovery.Web
```

Open `http://localhost:5233` (or `https://localhost:7240`). You will land on **Discover technology events**, populated with approved PUP CCIS sample events and live remaining seat counts. Opening `http://localhost:5233/health` returns HTTP `200` JSON with `"status": "Healthy"`, and daily rolling logs appear in `logs/`.

> [!NOTE]
> The local demo accounts below are seeded only when `ASPNETCORE_ENVIRONMENT=Development` and `Database:SeedDemoData=true`. Both auto-migration and demo seeding default to `false` in `appsettings.json`, and demo seeding is refused in `Production`.

| Role | Email | Password | Accessible workspace |
| --- | --- | --- | --- |
| ![Moderation: Admin](https://img.shields.io/badge/Admin-DC2626?style=flat-square) **Administrator** | `admin@cciscovery.local` | `Admin@123!` | Event discovery, Organizer workspace (`/Organizations/Manage`), Admin dashboard (`/Admin`) |
| ![Client: Organization](https://img.shields.io/badge/Organization-D97706?style=flat-square) **Organization (Client)** | `org.awscc@cciscovery.local` | `OrgRep@123!` | Event discovery, Organizer workspace (`/Organizations/Manage`) |
| ![Client: Student](https://img.shields.io/badge/Student-2563EB?style=flat-square) **Student (Client)** | `student@cciscovery.local` | `Student@123!` | Event discovery and student registration flow |

<details>
<summary>Alternative setup: Visual Studio F5 and local configuration overrides</summary>

### Visual Studio

1. Open `CCIScovery.sln` in Visual Studio 2022 or 2026.
2. Confirm `CCIScovery.Web` is the startup project and press **F5**.
3. `appsettings.Development.json` runs pending LocalDB migrations and idempotent demo seeding automatically on startup.

### Local overrides (`appsettings.Local.json`)

Copy `src/CCIScovery.Web/appsettings.Example.json` to `src/CCIScovery.Web/appsettings.Local.json` (gitignored) to override `ConnectionStrings:DefaultConnection` or `Logging:FileDirectory` without editing tracked files.

</details>

<br>

## Roles and workflow

All three roles share one ASP.NET Core MVC application, with dashboards and permissions gated by ASP.NET Core Identity policies (`Student`, `Organization`, `Administrator`). The client experience has two sides (**Students** and **Organizations**) supervised by an **Administrator** moderation gate.

| Side | Role | Core responsibilities |
| --- | --- | --- |
| ![Client: Student](https://img.shields.io/badge/Client-Student-2563EB?style=flat-square) | `Student` | Browse and filter approved events, inspect live seats, bookmark events, register or cancel, view personal schedule, and present attendance QR |
| ![Client: Organization](https://img.shields.io/badge/Client-Organization-D97706?style=flat-square) | `Organization` | Manage verified organization profile, create `Draft` events, submit events for approval (`PendingApproval`), view registered participants, and scan attendance QR codes |
| ![Moderation: Admin](https://img.shields.io/badge/Moderation-Admin-DC2626?style=flat-square) | `Administrator` | Verify organizations (`Pending` → `Verified`), review and approve or return submitted events (`PendingApproval` → `Approved` / `Rejected`), manage accounts, and monitor platform activity |

> [!IMPORTANT]
> Organizations never publish events directly to students. Every organization-created event starts as `Draft`, moves to `PendingApproval` on submission, and remains hidden from public discovery (`404 Not Found`) until an `Administrator` approves it.

```mermaid
flowchart LR
    Org["Client: Organization creates event (Draft -> PendingApproval)"]:::org --> Admin["Admin reviews submission"]:::admin
    Admin -- "Approve" --> Public["Public Event Discovery (Approved)"]:::approved
    Admin -- "Return for revision" --> Org
    Public --> Student["Client: Student discovers, registers & bookmarks"]:::student
    Student --> CheckIn["Client: Organization scans Student QR CheckInToken (Present)"]:::org

    classDef org fill:#FEF3C7,stroke:#D97706,color:#92400E,stroke-width:2px
    classDef admin fill:#FEE2E2,stroke:#DC2626,color:#991B1B,stroke-width:2px
    classDef approved fill:#DCFCE7,stroke:#16A34A,color:#166534,stroke-width:2px
    classDef student fill:#DBEAFE,stroke:#2563EB,color:#1E40AF,stroke-width:2px
```

<br>

## Features

CCIScovery is built in layers around the full campus event lifecycle, starting with a verified MVC foundation ready for parallel team development:

- ![Live](https://img.shields.io/badge/Live-16A34A?style=flat-square) **Event discovery and smart filtering:** Browse upcoming approved events on `/` and `/Events`, filter by organization (`AWSCC`, `GDG`, `ASCII`, `IBITS`, `TPG`, `MCC`, `JBECP`), category, delivery type (`OnSite`, `Online`, `Hybrid`), date range, or keyword search, and inspect event details with live remaining seats.
- ![Live](https://img.shields.io/badge/Live-16A34A?style=flat-square) **Authentication and role-based access control:** Register a student account on `/Auth/Register`, sign in on `/Auth/Login` with lockout and antiforgery protection, and enforce strict role policies on `/Admin` (`Administrator` only) and `/Organizations/Manage` (`Organization` or `Administrator`).
- ![Live](https://img.shields.io/badge/Live-16A34A?style=flat-square) **Database-enforced integrity:** EF Core Code-First baseline schema on Microsoft SQL Server enforces unique `(UserId, EventId)` registrations and bookmarks, unique QR `CheckInToken` values, unique organization short codes, and safe SQL Server delete rules.
- ![Live](https://img.shields.io/badge/Live-16A34A?style=flat-square) **Operational diagnostics and security headers:** `GET /health` probes SQL Server connectivity, `SecurityHeadersMiddleware` emits baseline browser security headers, and Serilog writes 14-day rolling logs into `logs/`.
- ![Next](https://img.shields.io/badge/Next_features-6366F1?style=flat-square) **Ready-to-build feature contracts:** Documented contracts in [`docs/feature-contracts.md`](docs/feature-contracts.md) let teammates build `Registrations`, `Bookmarks`, `Attendance` (QR check-in), `Organizations` (event publishing), and `Admin` (event approval and organization verification).

<br>

## How it works

CCIScovery uses the standard **ASP.NET Core MVC** structure inside `src/CCIScovery.Web/`: `Models/` holds entities, enums, and view models; `Data/` holds `AppDbContext`, migrations, and seeding; `Helpers/` holds domain calculators and cross-cutting utilities; `Controllers/` handles HTTP actions; and `Views/` holds Razor `.cshtml` templates.

Read [`docs/architecture.md`](docs/architecture.md) for boundary rules, state lifecycles, and accepted ADRs.

<br>

## Tech Stack

| Layer | Technology | Role |
| --- | --- | --- |
| Web framework | ASP.NET Core MVC (.NET 10.0 LTS, C# 14) | Server-rendered Razor views, routing, antiforgery, and MVC controllers |
| Data access | Entity Framework Core 10 (Code-First) | Strongly-typed migrations, entity configurations, and SQL projections |
| Database | Microsoft SQL Server (Azure SQL / LocalDB) | Primary cloud relational store on Azure SQL Database; LocalDB for local dev and offline fallback |
| Hosting | Azure App Service (.NET 10) | Managed cloud web host with built-in HTTPS and GitHub Actions deployment |
| Auth & RBAC | ASP.NET Core Identity | Password hashing, lockout, `HttpOnly` cookies, and `Student`/`Organization`/`Administrator` policies |
| Frontend UI | Bootstrap 5 + Razor | Responsive academic UI with zero Node.js build step in Visual Studio |
| Logging | Serilog (`Serilog.AspNetCore`) | Console output, request logging, and 14-day rolling files in `logs/` |
| Quality & tooling | xUnit, `WebApplicationFactory`, CSharpier | Automated unit and integration tests, `/warnaserror` builds, and consistent C# formatting |

<br>

## Project structure

```text
cciscovery/
├── .github/                  # CI workflow, PR template, issue forms, CODEOWNERS
├── docs/                     # Architecture, runbook, ERD, Git/PR, UI, QA, ADRs, COMP 019 guides
├── logs/                     # Daily Serilog application logs (tracked folder, ignored *.log)
├── scripts/                  # Documentation and repository hygiene checker (verify-docs.mjs)
├── src/CCIScovery.Web/       # ASP.NET Core MVC application
│   ├── Controllers/          # MVC controllers (Events, Auth, Admin, Organizations, Error)
│   ├── Data/                 # AppDbContext, migrations, DatabaseInitializer, DemoDataSeeder
│   ├── Helpers/              # Calculators, time/enum helpers, options, health & security middleware
│   ├── Models/               # Domain entities, Enums/, and ViewModels/
│   ├── Views/                # Razor views (Events, Auth, Admin, Organizations, Shared)
│   └── wwwroot/              # Static assets and bundled Bootstrap 5 library
├── tests/CCIScovery.Tests/   # xUnit unit and in-process integration test suite
├── Directory.Build.props     # Shared .NET 10, C# 14, analyzer, and TreatWarningsAsErrors settings
├── Directory.Packages.props  # Central Package Management versions
└── CCIScovery.sln            # Visual Studio solution
```

<br>

## Branching and pull requests

`dev` is the **default integration branch** and `prod` is the **protected production release branch** (enforced by branch rules). Every feature slice is built on its own branch created from `dev` and merged through a structured pull request using [`.github/PULL_REQUEST_TEMPLATE.md`](.github/PULL_REQUEST_TEMPLATE.md). Full step-by-step instructions, `prod` branch rules, and a filled PR example live in [`docs/git-and-pr-guide.md`](docs/git-and-pr-guide.md).

### Branch naming convention

| Type | Pattern | Target base | Example |
| --- | --- | --- | --- |
| ![Polish](https://img.shields.io/badge/polish-2563EB?style=flat-square) | `polish/<short-name>` | `dev` | `polish/events-filter-spacing` |
| ![Fix](https://img.shields.io/badge/fix-D97706?style=flat-square) | `fix/<short-name>` | `dev` | `fix/seat-count-after-cancel` |
| ![Docs](https://img.shields.io/badge/docs-6366F1?style=flat-square) | `docs/<short-name>` | `dev` | `docs/doc-x1-comp019-alignment` |
| ![QA](https://img.shields.io/badge/qa-0D9488?style=flat-square) | `qa/<short-name>` | `dev` | `qa/qa-ch1-finals-verification` |
| ![Release](https://img.shields.io/badge/prod-DC2626?style=flat-square) | `dev` → `prod` | `prod` | Milestone release PR after full QA and CI pass |

### Pre-PR verification checklist

- [ ] Fresh branch created from up-to-date `dev` (`polish/*`, `fix/*`, `docs/*`, or `qa/*` — never reuse archived `feat/be-*` or `feat/fe-*` branches)
- [ ] PR titled `[<TAG>] <Short imperative title>` (for example: `[POLISH] Refine event card spacing` or `[DOC-X1] Align COMP 019 mapping`)
- [ ] Formatted cleanly with `dotnet csharpier format .` and verified with `dotnet csharpier check .`
- [ ] Passed `dotnet build CCIScovery.sln --configuration Release /warnaserror` (0 warnings, 0 errors)
- [ ] Passed `dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal`
- [ ] Passed `node scripts/verify-docs.mjs` (no stubs or broken links)
- [ ] PR filled out honestly using [`.github/PULL_REQUEST_TEMPLATE.md`](.github/PULL_REQUEST_TEMPLATE.md) (`Summary → Changes → [Breaking Changes] → [Screenshots] → Testing & Verification → Additional Notes`)

<details>
<summary>Quick commands: create a branch from dev, run all checks, and push</summary>

From the repository root (`cciscovery/`):

```powershell
# Create a fresh branch from dev (default branch)
git checkout dev
git pull origin dev
git checkout -b polish/your-change-name

# Format and run all standing checks before pushing
dotnet csharpier format .
dotnet csharpier check .
dotnet build CCIScovery.sln --configuration Release /warnaserror
dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
node scripts/verify-docs.mjs

# Push and open a PR targeting dev titled: [POLISH] Concise imperative title
git push -u origin polish/your-change-name
```

</details>

<br>

## Documentation

| Guide | Purpose |
| --- | --- |
| [Documentation hub](docs/README.md) | Overview and reading order for teammates |
| [Architecture](docs/architecture.md) | Standard ASP.NET Core MVC layout, boundaries, state lifecycles, and vocabulary |
| [Runbook](docs/runbook.md) | Setup, LocalDB migrations, verification commands, troubleshooting, and recovery |
| [Azure deployment & fallback](docs/azure-deployment.md) | Azure App Service + Azure SQL setup, SSMS/Query Editor, and LocalDB fallback |
| [Database schema](docs/database-schema.md) | Baseline ERD, constraints, delete rules, and seed data (owned by Charles) |
| [MVC development guide](docs/mvc-development-guide.md) | Step-by-step recipe for building new MVC features |
| [Feature contracts](docs/feature-contracts.md) | Live status and acceptance contracts for upcoming features |
| [Development roadmap](docs/roadmap.md) | Per-person Task IDs, file allowlists, and strict guardrails for parallel development |
| [Branching & PR guide](docs/git-and-pr-guide.md) | Branch-per-feature workflow, commit discipline, and PR template guide |
| [Frontend & UI guide](docs/frontend-ui-guide.md) | Razor view conventions, Bootstrap 5 layout, UI concept implementation (Alex Berin), and backend handoff contract |
| [Team workflow](docs/team-workflow.md) | Role assignments, Git branching strategy, PR standards, and timeline |
| [QA test plan](docs/qa-test-plan.md) | Criteria for Finals verification matrix and student usability script |
| [COMP 019 mapping](docs/comp019-mapping.md) | SDLC, MVC, SOLID, Git, and QA mapping for the course documentation report |
| [Architecture decisions](docs/decisions/README.md) | Accepted ADRs documenting major technical choices |
| [Test suite guide](tests/CCIScovery.Tests/README.md) | How to run and extend the unit and integration tests |
| [Pull request template](.github/PULL_REQUEST_TEMPLATE.md) | Standard PR structure (`Summary`, `Changes`, `Testing & Verification`, `Additional Notes`) |
| [Contributing](CONTRIBUTING.md) | Quick contributor overview and schema migration checklist |
| [Changelog](CHANGELOG.md) | Notable project milestones and releases |

<br>

## Team

Built by the PUP CCIS AppDev Group for **COMP 019 (Applications Development and Emerging Technologies)**:

| Member | Primary role | Assignment |
| --- | --- | --- |
| **Alex Berin** (`@alxxrzfyr`) | Scrum Master & Frontend Lead (All Frontend) | All Razor UI & assets (`Views/**/*.cshtml`, `wwwroot/css/`, `wwwroot/js/`, `Views/Shared/_Layout.cshtml`), implementing UI concepts across every workspace, plus GitHub repo, CI/CD, `.github/`, PR reviews, and `AppDbContext` coordination |
| **Levy Delos Reyes** | Backend Developer (Track A: Student Journey & Attendance) | `Registrations`, `Bookmarks` & Personal Schedule, and `Attendance` backend (`Controllers/`, `Models/ViewModels/`, pure `Helpers/`, minimal unstyled placeholder views, and xUnit tests) |
| **Charles Galano** | Backend Developer (Track B: Organization, Admin & Schema Evolution) | `Organizations` and `Admin` backend (`Controllers/`, `Models/ViewModels/`, minimal unstyled placeholder views, and xUnit tests) plus database schema evolution (`Models/` entities & `Data/Migrations/`, coordinated with Alex Berin) |
| **Xander Rodriguez** | Business Analyst & Documentation | `docs/` narrative alignment, user stories, requirements, and COMP 019 final report |
| **Charlotte Almieda** | QA Tester & Usability | `docs/qa-test-plan.md`, Criteria for Finals manual verification, 5+ student usability tests, and bug reports |

<br>

## License

Released under the [MIT License](LICENSE). Copyright (c) 2026 CCIScovery Team (PUP CCIS, COMP 019).

**Non-Affiliation & Trademark Notice:** All student organization names, community brands, logos, and marks referenced in CCIScovery remain the property of their respective owners and are displayed solely for illustrative and educational purposes. CCIScovery is an independent academic project and is not officially affiliated with, endorsed by, or sponsored by any listed organization or parent brand.
