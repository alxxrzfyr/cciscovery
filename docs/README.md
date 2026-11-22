# CCIScovery Documentation

This folder is the engineering reference for CCIScovery, the centralized technology event discovery and management platform for the College of Computer and Information Sciences (CCIS) at Polytechnic University of the Philippines (Main Campus). Everything a teammate needs to build, test, run, and document the platform lives here.

## Where to start

- **[Architecture](architecture.md):** System overview, Vertical Slice Architecture in ASP.NET Core MVC, ownership boundaries, state lifecycles, principles, domain vocabulary, and accepted ADRs.
- **[Runbook](runbook.md):** Local prerequisites, Visual Studio and CLI setup, SQL Server LocalDB configuration, EF Core migrations, verification commands, troubleshooting, and recovery.
- **[Database schema](database-schema.md):** Baseline Entity-Relationship Diagram (ERD), table definitions, foreign-key delete rules, unique constraints, and local development seed accounts (schema evolution owned by Charles).
- **[Vertical slicing guide](vertical-slicing-guide.md):** Step-by-step recipe for adding the remaining slices (`Registrations`, `Bookmarks`, `Attendance`, `Organizations`, and `Admin`) without stepping on other teammates' branches.
- **[Branching & PR guide](git-and-pr-guide.md):** One-branch-per-feature Git workflow, commit hygiene, and how to fill out `.github/PULL_REQUEST_TEMPLATE.md` cleanly.
- **[Frontend & UI guide](frontend-ui-guide.md):** Razor view conventions, Bootstrap 5 layout, semantic placeholder CSS hooks, form validation, and accessibility checks for Levy, Xander, and Charlotte.
- **[Team workflow](team-workflow.md):** Team role split, Git branching strategy, pull request workflow, CSharpier formatting rules, and the November 22 to December 15, 2026 development schedule.
- **[QA test plan](qa-test-plan.md):** Criteria for Finals test matrix, student usability test protocol, and automated versus manual QA checklists.
- **[COMP 019 mapping](comp019-mapping.md):** Explicit mapping of COMP 019 concepts (SDLC, MVC, SOLID Principles, Git, and QA Testing) to concrete files and types in this repository.
- **[Architecture Decision Records](decisions/README.md):** Index of accepted ADRs explaining why the team chose vertical slicing, ASP.NET Core Identity with SQL Server, .NET 10 LTS, Bootstrap 5, Serilog, and CSharpier.
