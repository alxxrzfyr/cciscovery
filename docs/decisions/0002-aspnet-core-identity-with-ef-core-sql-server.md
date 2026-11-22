# ADR 0002: ASP.NET Core Identity with EF Core Code-First on SQL Server

- **Status:** Accepted
- **Date:** 2026-11-22
- **Deciders:** CCIScovery Team (Confirmed product decision D2)

## Context

COMP 019 mandates Entity Framework Core (Code-First) connected to Microsoft SQL Server, full CRUD capabilities, and a working Login and Registration interface with role-based access control (`Student`, `Organization`, `Administrator`). The project brief also highlights a critical invariant: a student must never be able to register for the same event twice.

## Decision

1. Use **ASP.NET Core Identity** (`ApplicationUser : IdentityUser<int>` and `IdentityRole<int>`) integrated directly into `AppDbContext : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>`.
2. Keep the four domain tables alongside Identity tables: `Organizations`, `Events`, `Registrations`, and `Bookmarks`, configured via per-entity `IEntityTypeConfiguration<T>` classes in `Infrastructure/Data/Configurations/`.
3. Enforce relational invariants in SQL:
   - `UNIQUE (UserId, EventId)` on `Registrations` and `Bookmarks`.
   - `UNIQUE (CheckInToken)` on `Registrations`.
   - `UNIQUE (ShortCode)` on `Organizations`.
   - Explicit `DeleteBehavior.Restrict` on `Event.OrganizationId`, `Event.CreatedByUserId`, `Registration.UserId`, and `Bookmark.UserId`, `DeleteBehavior.SetNull` on `ApplicationUser.OrganizationId`, and `DeleteBehavior.Cascade` only on `Registration.EventId` and `Bookmark.EventId` to prevent SQL Server multiple cascade path failures.
4. Use **SQL Server LocalDB** (`Microsoft.EntityFrameworkCore.SqlServer`) with real Code-First migrations (`InitialCreate`) for local development and course submission, and **in-memory SQLite with `PRAGMA foreign_keys = ON`** inside `WebApplicationFactory<Program>` for fast, cross-platform xUnit integration tests in GitHub Actions CI.

## Alternatives considered

1. **Custom `Users` table + Cookie Authentication**: Rejected because ASP.NET Core Identity provides audited PBKDF2 password hashing, account lockout, security stamps, normalized email uniqueness, and standard role claims out of the box, reducing security mistakes on a tight academic timeline.
2. **EF Core InMemory provider for tests**: Rejected because EF InMemory does not enforce `UNIQUE` indexes or foreign keys and would hide duplicate-registration bugs.

## Consequences

- **Positive:** Standard, well-documented Identity security posture (lockout, password policy, `HttpOnly` cookie, antiforgery) and SQL-enforced duplicate prevention.
- **Positive:** Automated tests run in seconds on both Windows and Linux CI while still proving real relational constraints; SQL Server LocalDB migrations are additionally verified against `MSSQLLocalDB`.
- **Tradeoff:** Identity adds `AspNet*` tables to the SQL Server database alongside the four domain tables; documented clearly in `docs/database-schema.md`.

## Verification

- `DatabaseConstraintsTests` proves duplicate `(UserId, EventId)` registrations, duplicate bookmarks, duplicate `CheckInToken`, and invalid foreign keys throw `DbUpdateException`.
- `AuthAndRbacTests` proves registration role pinning (`Student`), lockout/password policy, antiforgery rejection, open-redirect protection, and role-based access enforcement.
- Live `dotnet ef database update` verifies the SQL Server `InitialCreate` migration applies cleanly on `MSSQLLocalDB`.
