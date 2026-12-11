# Changelog

All notable changes to CCIScovery are documented in this file. Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Changed

- Simplified `src/CCIScovery.Web/` to standard ASP.NET Core MVC folders (`Controllers/`, `Models/`, `Views/`, `Data/`, `Helpers/`), consolidated EF Core entity configurations into `AppDbContext`, regenerated `InitialCreate` under `Data/Migrations/`, and updated `tests/CCIScovery.Tests/` and documentation (`ADR 0004`, `docs/mvc-development-guide.md`, `docs/feature-contracts.md`).

### Added

- ASP.NET Core MVC (.NET 10.0 LTS, C# 14) Vertical Slice Architecture solution (`CCIScovery.sln`, `src/CCIScovery.Web`, `tests/CCIScovery.Tests`) with `Directory.Build.props` (`TreatWarningsAsErrors`, `AnalysisLevel=latest-recommended`) and Central Package Management (`Directory.Packages.props`).
- EF Core Code-First `AppDbContext` integrated with ASP.NET Core Identity (`ApplicationUser`, `IdentityRole<int>`) and domain tables (`Organizations`, `Events`, `Registrations`, `Bookmarks`) with SQL `UNIQUE` constraints, safe SQL Server delete behaviors, initial migration (`InitialCreate`), and idempotent local development seeding (`DemoDataSeeder`).
- Authentication and role-based access control (`Features/Auth` with Login, Student Register, Logout, AccessDenied; role-protected `Admin` and `Organizations` workspace entry points; baseline browser security headers).
- Live **Event Discovery** tracer-bullet slice (`Features/Events`) with search, organization, category, event type, and date filters, paginated SQL projections, event details, and live remaining-seat calculation.
- Operational `/health` JSON endpoint with EF Core database probe and Serilog daily rolling file logging into `logs/`.
- Local `.NET` tool manifest (`dotnet-tools.json`) pinning `dotnet-ef` (`10.0.15`) and `csharpier` (`1.4.1`) with `.csharpierrc.json` and `.csharpierignore`.
- Automated xUnit unit and in-process integration test suite using relational in-memory SQLite with foreign keys enabled.
- GitHub Actions CI workflow (`.github/workflows/ci.yml`), pull request template, issue templates, `CODEOWNERS`, documentation verification script (`scripts/verify-docs.mjs`), complete engineering documentation under `docs/`, and project `README.md`.
