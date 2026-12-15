# Architecture Decision Records

This directory records consequential architectural decisions for CCIScovery: choices that shape ownership, data integrity, dependencies, security boundaries, or team workflow. Decisions are immutable once accepted; a later change supersedes an earlier record rather than rewriting history.

## Accepted decisions

| ID | Title | Status | Date |
| --- | --- | --- | --- |
| [0001](0001-vertical-slice-architecture.md) | Vertical Slice Architecture inside ASP.NET Core MVC | Superseded by [0004](0004-standard-mvc-folder-structure.md) | 2026-11-22 |
| [0002](0002-aspnet-core-identity-with-ef-core-sql-server.md) | ASP.NET Core Identity with EF Core Code-First on SQL Server | Accepted | 2026-11-22 |
| [0003](0003-net10-lts-bootstrap5-and-serilog-file-logging.md) | .NET 10 LTS, Bootstrap 5, Serilog File Logging, and CSharpier | Accepted | 2026-11-22 |
| [0004](0004-standard-mvc-folder-structure.md) | Standard ASP.NET Core MVC Folder Structure | Accepted | 2026-11-27 |
| [0005](0005-azure-blob-storage-for-uploads.md) | Azure Blob Storage (Free Tier LRS Hot) for Runtime Uploads | Accepted | 2026-12-15 |
| [0006](0006-nunit-test-framework.md) | Migrate Test Suite to NUnit 4 | Accepted | 2026-12-16 |

## When to write a new ADR

Write a new numbered ADR (`NNNN-short-title.md`) whenever a change introduces a new package dependency (for example a QR code generator library), changes authentication/authorization rules, alters a database constraint strategy, or changes deployment topology. Keep slice-local implementation choices in the slice's own `README.md` or pull request summary.
