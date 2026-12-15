# CCIScovery Documentation

This folder is the engineering reference for CCIScovery, the centralized technology event discovery and management platform for the College of Computer and Information Sciences (CCIS) at Polytechnic University of the Philippines (Main Campus). Everything a teammate needs to build, test, run, and document the platform lives here.

## Where to start

- **[Architecture](architecture.md):** System overview, standard ASP.NET Core MVC structure, ownership boundaries, state lifecycles, principles, domain vocabulary, and accepted ADRs.
- **[Runbook](runbook.md):** Local prerequisites, Visual Studio and CLI setup, SQL Server LocalDB configuration, EF Core migrations, verification commands, troubleshooting, and recovery.
- **[Azure deployment & fallback](azure-deployment.md):** Step-by-step guide for hosting CCIScovery on Azure App Service + Azure SQL Database + Azure Blob Storage (Free Tier LRS Hot), inspecting tables in Query Editor or SSMS, and using LocalDB + local disk as an offline fallback.
- **[Database schema](database-schema.md):** Baseline Entity-Relationship Diagram (ERD), table definitions, foreign-key delete rules, unique constraints, and local development seed accounts (schema evolution owned by Charles).
- **[MVC development guide](mvc-development-guide.md):** Step-by-step recipe for adding new MVC features across `Controllers/`, `Models/`, and `Views/` without stepping on other teammates' branches.
- **[Feature contracts](feature-contracts.md):** Live MVC routes, ViewModels, POST inputs, and `TempData` contracts for `Auth`, `Events`, `Registrations`, `Bookmarks`, `Attendance`, `Organizations`, `Admin`, and `Live Updates`.
- **[Development roadmap](roadmap.md):** Per-person task roadmap and strict guardrails for Alex, Levy, Charles, Xander, and Charlotte.
- **[Branching & PR guide](git-and-pr-guide.md):** One-branch-per-feature Git workflow, commit hygiene, and how to fill out `.github/PULL_REQUEST_TEMPLATE.md` cleanly.
- **[Frontend & UI guide](frontend-ui-guide.md):** Razor view conventions, Bootstrap 5 layout, UI concept implementation owned by Alex Berin (Frontend Lead), backend-to-frontend handoff contract, form validation, and accessibility checks.
- **[Team workflow](team-workflow.md):** Team role split, Git branching strategy, pull request workflow, CSharpier formatting rules, and the November 22 to December 15, 2026 development schedule.
- **[QA test plan](qa-test-plan.md):** Criteria for Finals test matrix, student usability test protocol, and automated versus manual QA checklists.
- **[COMP 019 mapping](comp019-mapping.md):** Explicit mapping of COMP 019 concepts (SDLC, MVC, SOLID Principles, Git, and QA Testing) to concrete files and types in this repository.
- **[Architecture Decision Records](decisions/README.md):** Index of accepted ADRs (0001–0005) explaining why the team chose standard MVC, ASP.NET Core Identity with SQL Server, .NET 10 LTS, Bootstrap 5, Serilog, CSharpier, and optional Azure Blob Storage (Free Tier LRS Hot) for runtime uploads ([ADR 0005](decisions/0005-azure-blob-storage-for-uploads.md)).
