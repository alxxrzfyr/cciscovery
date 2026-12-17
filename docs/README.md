# CCIScovery Documentation

> **At a Glance:** CCIScovery is an ASP.NET Core MVC (`.NET 10 LTS / C# 14`) event discovery and management hub for **PUP CCIS (Sta. Mesa)**. All core features (`DB-C0`, `BE-L1..L5`, `BE-C1..C5`, `FE-A1..A6`) are **complete and merged into `dev`** with **288 passing NUnit 4 tests**. QA results live inside [`qa-test-plan.md`](qa-test-plan.md) with **Xander Rodriguez** as Documentation Lead.

---

## Start Here by Role

| Your Role | Read First (3-Second Route) | Then Read |
| --- | --- | --- |
| **AI Coding Agents** | [`AGENTS.md`](../AGENTS.md) (rules, invariants, 5-command gate) | [`feature-contracts.md`](feature-contracts.md) → [`mvc-development-guide.md`](mvc-development-guide.md) → [`roadmap.md`](roadmap.md) |
| **Developers (Polish / Fixes)** | [`CONTRIBUTING.md`](../CONTRIBUTING.md) (branch fresh from `dev`) | [`runbook.md`](runbook.md) → [`frontend-ui-guide.md`](frontend-ui-guide.md) → [`git-and-pr-guide.md`](git-and-pr-guide.md) |
| **Cloud Deployers** | [`azure-deployment.md`](azure-deployment.md) (App Service, Azure SQL, Blob Storage LRS Hot, LocalDB fallback) | [`database-schema.md`](database-schema.md) → [`runbook.md`](runbook.md) |
| **QA & Course Documentation** | [`qa-test-plan.md`](qa-test-plan.md) (Criteria for Finals & usability script) | [`comp019-mapping.md`](comp019-mapping.md) → [`tests/CCIScovery.Tests/README.md`](../tests/CCIScovery.Tests/README.md) → [`roadmap.md`](roadmap.md) |

---

## Documentation Index

### 1. Core Engineering & Architecture

- **[Architecture](architecture.md):** System overview, standard ASP.NET Core MVC structure, ownership boundaries, state lifecycles, domain vocabulary, and accepted ADRs.
- **[Feature Contracts](feature-contracts.md):** Live MVC routes, ViewModels, `POST` inputs, authorization policies, and `TempData` contracts across all 11 controllers (`Auth`, `Events`, `Registrations`, `Bookmarks`, `Attendance`, `Organizations`, `Admin`, `Profile`, `Live`, `Info`, and `Error`).
- **[MVC Development Guide](mvc-development-guide.md):** Conventions for `sealed` controllers, direct `AppDbContext` queries, security/antiforgery enforcement, NUnit 4 testing, and historical Stage 1 / Stage 2 context.
- **[Frontend & UI Guide](frontend-ui-guide.md):** Modular Razor views, shared partials (`Views/Shared/`), verified stylesheets (`wwwroot/css/`), vanilla JS scripts (`wwwroot/js/`), Philippine Time / enum formatting, and WCAG AA accessibility checklist.
- **[Database Schema](database-schema.md):** Baseline 5-table Entity-Relationship Diagram (`AspNetUsers`, `Organizations`, `Events`, `Registrations`, `Bookmarks`), constraints, delete rules, and local dev seed accounts.

### 2. Operations, Local Setup & Cloud Deployment

- **[Runbook](runbook.md):** Local prerequisites, Visual Studio & CLI setup, `MSSQLLocalDB` configuration, EF Core migrations, dev seed credentials, standing verification commands, and troubleshooting.
- **[Azure Deployment & Fallback](azure-deployment.md):** Step-by-step guide for hosting CCIScovery on Azure App Service + Azure SQL Database + Azure Blob Storage (Free Tier LRS Hot), Query Editor / SSMS inspection, and offline LocalDB + local disk fallback.

### 3. Workflow, Governance & Roadmap

- **[Agent Guardrails (`AGENTS.md`)](../AGENTS.md):** Mandatory pre-flight routine, legacy branch freeze, schema lock, client/admin workflow invariants, tech stack lock, and 5 verification commands.
- **[Contributing Guide (`CONTRIBUTING.md`)](../CONTRIBUTING.md):** Quick-start checklist for branching fresh from `dev`, formatting with CSharpier, verifying tests/docs, and opening scoped PRs.
- **[Branching & PR Guide](git-and-pr-guide.md):** `prod`/`dev` branching rules, `polish/*`, `fix/*`, `docs/*`, and `qa/*` branch workflows, commit hygiene, and `.github/PULL_REQUEST_TEMPLATE.md` standards.
- **[Team Workflow](team-workflow.md):** Canonical 5-member roster, repository ownership, PR review rules, and the Nov 22 – Dec 15, 2026 schedule.
- **[Development Roadmap](roadmap.md):** Completed engineering slices (`DB-C0`, `BE-L1..L5`, `BE-C1..C5`, `FE-A1..A6`), active QA/Docs tasks (`QA-CH1..CH2`, `DOC-X1..X2`), and post-implementation agent prompt template.

### 4. QA, Testing & Course Mapping

- **[QA Test Plan](qa-test-plan.md):** Criteria for Finals verification matrix, 5-participant student usability test protocol, and automated NUnit 4 test execution.
- **[Test Suite Guide (`tests/CCIScovery.Tests/README.md`)](../tests/CCIScovery.Tests/README.md):** NUnit 4 conventions (`[TestFixture]`, `[Test]`, `[TestCase]`, `[OneTimeSetUp]`/`[OneTimeTearDown]`), Arrange-Act-Assert unit tests, and SQLite `WebApplicationFactory` integration tests (288 total tests).
- **[COMP 019 Concept Mapping](comp019-mapping.md):** Explicit mapping of COMP 019 course concepts (SDLC, MVC, SOLID Principles, Git, QA & NUnit 4 Testing) to concrete repository files and types.

### 5. Architecture Decision Records (`docs/decisions/`)

See [`decisions/README.md`](decisions/README.md) for the full ADR policy and index:

| ADR | Decision | Status |
| --- | --- | --- |
| [0001](decisions/0001-vertical-slice-architecture.md) | Vertical Slice Architecture inside ASP.NET Core MVC | Superseded by [0004](decisions/0004-standard-mvc-folder-structure.md) |
| [0002](decisions/0002-aspnet-core-identity-with-ef-core-sql-server.md) | ASP.NET Core Identity with EF Core Code-First on SQL Server | Accepted |
| [0003](decisions/0003-net10-lts-bootstrap5-and-serilog-file-logging.md) | .NET 10 LTS, Bootstrap 5, Serilog File Logging, and CSharpier | Accepted |
| [0004](decisions/0004-standard-mvc-folder-structure.md) | Standard ASP.NET Core MVC Folder Structure | Accepted |
| [0005](decisions/0005-azure-blob-storage-for-uploads.md) | Azure Blob Storage (Free Tier LRS Hot) for Runtime Uploads | Accepted |
| [0006](decisions/0006-nunit-test-framework.md) | Migrate Test Suite to NUnit 4 | Accepted |
