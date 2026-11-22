# ADR 0003: .NET 10 LTS, Bootstrap 5, Serilog File Logging, and CSharpier

- **Status:** Accepted
- **Date:** 2026-11-22
- **Deciders:** CCIScovery Team (Confirmed product decision D3 + team lead formatting standard)

## Context

All five team members work on Windows laptops with Visual Studio (and GitHub Actions runs on Ubuntu Linux). The team needs a stable LTS runtime, a zero-friction frontend setup for Razor views, structured daily log files in a dedicated `logs/` folder for debugging and QA bug reports, and automatic C# code formatting so pull requests remain readable without style bikeshedding.

## Decision

1. **Pin .NET 10.0 LTS (`net10.0`, C# 14)** via `global.json` (`10.0.100`, `rollForward: latestFeature`) and `Directory.Build.props`, paired with Central Package Management (`Directory.Packages.props`) and `AnalysisLevel=latest-recommended` + `TreatWarningsAsErrors=true`.
2. **Use Bootstrap 5** bundled locally under `src/CCIScovery.Web/wwwroot/lib/` with a lightweight semantic stylesheet (`wwwroot/css/site.css`) using replaceable starter variables (leaving final colors and typography open for UI/UX), requiring zero Node.js build step to press F5 in Visual Studio.
3. **Use `Serilog.AspNetCore` (`10.0.0`)** with console output and a daily rolling file sink writing to `logs/cciscovery-YYYYMMDD.log` (14-day retention), structured request logging (`UseSerilogRequestLogging`), and source-generated `[LoggerMessage]` delegates in application code. Test runs disable the file sink via `Logging:DisableFileSink=true`.
4. **Enforce CSharpier (`1.4.1`)** as a local `.NET` tool (`dotnet-tools.json`) configured by `.csharpierrc.json` and `.csharpierignore` (excluding generated `Migrations/`), verified automatically in `.github/workflows/ci.yml` via `dotnet csharpier check .`.

## Alternatives considered

1. **.NET 11 STS**: Rejected because .NET 11 is Short-Term Support and teammates working from existing Visual Studio installs already standardize on .NET 10 LTS (matching class exercises).
2. **Tailwind CSS v4 CLI pipeline**: Rejected to avoid requiring every teammate to run a parallel Node CSS watcher during Visual Studio F5 debugging.
3. **Built-in `ILogger` without file sink**: Rejected because the team explicitly requires persistent log files in `logs/` for QA bug triage (Charlotte) and runtime diagnostics.

## Consequences

- **Positive:** One-click Visual Studio F5 startup, reproducible package versions across projects, consistent formatting across all 5 contributors, and clean rolling logs for bug reports.
- **Tradeoff:** Contributors run `dotnet tool restore` once after cloning and `dotnet csharpier format .` before pushing.

## Verification

- `dotnet csharpier check .` passes locally and in CI.
- `dotnet build CCIScovery.sln --configuration Release /warnaserror` succeeds with zero warnings under .NET 10 / C# 14.
- Live Development run creates `logs/cciscovery-YYYYMMDD.log` inside `logs/`.
