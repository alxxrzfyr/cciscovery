# Database Schema

> **Ownership note:** **Charles Galano** owns database schema evolution (`Models/` entities and `Data/Migrations/`, coordinated with **Alex Berin** on `AppDbContext`) as well as provisioning and inspecting **Azure SQL Database** (via Azure Portal Query Editor or SSMS, with optional assist from Levy); **Levy Delos Reyes** does not modify the database schema or create migrations. The current **5-table MVP baseline** (`AspNetUsers`/Identity, `Organizations`, `Events`, `Registrations`, `Bookmarks`) supports all remaining feature slices without mandatory schema changes.

CCIScovery uses **Entity Framework Core 10 (Code-First)** targeting **Microsoft SQL Server** (**Azure SQL Database** in cloud production, **SQL Server LocalDB** for local development and offline fallback) via `AppDbContext : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>`. All entity configurations are defined cleanly in `OnModelCreating` inside `src/CCIScovery.Web/Data/AppDbContext.cs`.

## Entity-Relationship Diagram

```mermaid
erDiagram
    AspNetUsers ||--o{ Events : creates
    AspNetUsers ||--o{ Registrations : makes
    AspNetUsers ||--o{ Bookmarks : saves
    Organizations ||--o{ AspNetUsers : represented_by
    Organizations ||--o{ Events : hosts
    Events ||--o{ Registrations : has
    Events ||--o{ Bookmarks : saved_in

    AspNetUsers {
        int Id PK
        string FullName
        string Email UK
        string PasswordHash
        string StudentNumber
        string ProgramCode
        int OrganizationId FK
        datetime CreatedAtUtc
    }

    Organizations {
        int OrganizationId PK
        string Name
        string ShortCode UK
        string Description
        string ContactEmail
        string Status
        datetime CreatedAtUtc
    }

    Events {
        int EventId PK
        int OrganizationId FK
        int CreatedByUserId FK
        string Title
        string Description
        string Category
        string EventType
        datetime StartDateUtc
        datetime EndDateUtc
        datetime RegistrationDeadlineUtc
        string Venue
        string VenueMapUrl
        string PosterPath
        int Capacity
        string Status
        datetime CreatedAtUtc
        datetime UpdatedAtUtc
    }

    Registrations {
        int RegistrationId PK
        int UserId FK
        int EventId FK
        datetime RegisteredAtUtc
        string Status
        string AttendanceStatus
        datetime CheckedInAtUtc
        string CheckInToken UK
    }

    Bookmarks {
        int BookmarkId PK
        int UserId FK
        int EventId FK
        datetime CreatedAtUtc
    }
```

ASP.NET Core Identity also creates its standard supporting tables (`AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens`, `AspNetRoleClaims`) with integer primary keys (`int`).

> **Runtime uploads (`PosterStorage` & `ProfileImages`):** Event posters (`/uploads/posters/<guid>.<ext>`), organization logos (`org-{id}.image`), and student profile photos (`student-{id}.image`) are never stored as SQL `varbinary` blobs. In cloud production (`Uploads:BlobConnectionString` set), they persist in a private Azure Blob Storage container (`uploads`, Free Tier LRS Hot) via `BlobUploadStore` with a bounded 48 MB in-memory cache; locally and in tests, they fall back automatically to disk (`wwwroot/uploads/posters/` and `App_Data/profiles/`), keeping the 5-table baseline schema unchanged.

## Core constraints and delete rules

| Table | Constraint / Index | Purpose |
| --- | --- | --- |
| `Registrations` | `UNIQUE (UserId, EventId)` | Enforces the brief's rule preventing duplicate event registrations at the SQL layer |
| `Registrations` | `UNIQUE (CheckInToken)` | Guarantees every event attendance QR token maps to exactly one registration |
| `Registrations` | `INDEX (EventId, Status)` | Speeds up SQL projections counting confirmed registrations per event |
| `Bookmarks` | `UNIQUE (UserId, EventId)` | Prevents duplicate bookmarks for the same student and event |
| `Organizations` | `UNIQUE (ShortCode)` | Keeps organization badges (`AWSCC`, `GDG`, `ASCII`, etc.) unambiguous |
| `Events` | `INDEX (Status, StartDateUtc)` | Speeds up public discovery queries filtering `Status = 'Approved'` ordered by start time |
| `Events` | `INDEX (Status, EndDateUtc, StartDateUtc)` | Speeds up upcoming/past approved event discovery, organization feeds, and admin moderation counts |

Foreign-key delete behaviors are explicitly chosen to avoid SQL Server multiple cascade path errors:

- `AspNetUsers.OrganizationId → Organizations.OrganizationId`: `SetNull`
- `Events.OrganizationId → Organizations.OrganizationId`: `Restrict`
- `Events.CreatedByUserId → AspNetUsers.Id`: `Restrict`
- `Registrations.UserId → AspNetUsers.Id`: `Restrict`
- `Registrations.EventId → Events.EventId`: `Cascade`
- `Bookmarks.UserId → AspNetUsers.Id`: `Restrict`
- `Bookmarks.EventId → Events.EventId`: `Cascade`

## Seeded local development & cloud bootstrap data

When `ASPNETCORE_ENVIRONMENT=Development` and `Database:SeedDemoData=true`, `DemoDataSeeder` idempotently creates:

- **3 roles**: `Student`, `Organization`, `Administrator`.
- **8 CCIS organizations**: `AWSCC`, `GDG`, `ASCII`, `IBITS`, `TPG`, `MCC`, `JBECP` (`Verified`), and `CNCP` (`Pending`).
- **3 demo accounts**: `admin@cciscovery.local` (`Admin@123!`), `org.awscc@cciscovery.local` (`OrgRep@123!`), and `student@cciscovery.local` (`Student@123!`).
- **6 sample events**: 5 `Approved` events across varied categories/types/capacities (including one 1-seat full hackathon and one workshop with 1 confirmed registration) plus 1 `PendingApproval` event (`MCC Game Dev Night (Pending Review)`) verifying unapproved events stay hidden from public discovery.

In cloud `Production` (Azure App Service + Azure SQL Database), `Database:SeedDemoData` is refused. Instead, setting `Database__SeedOrganizations=true` populates the 8 canonical CCIS organizations without demo credentials, and `Database__BootstrapAdminEmail` + `Database__BootstrapAdminPassword` create the initial `Administrator` account (see [`azure-deployment.md`](azure-deployment.md)).
