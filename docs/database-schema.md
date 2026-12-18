# Database Schema

> **At a Glance — Locked 5-Table Baseline (`AppDbContext.cs`)**
>
> | Table | Key / Columns | Key Constraints & Indexes | Delete Rules (to avoid SQL Server cascade cycles) |
> | --- | --- | --- | --- |
> | **`AspNetUsers`** | `Id` (PK), `FullName` (120), `StudentNumber` (32), `ProgramCode` (32), `OrganizationId` (FK), `CreatedAtUtc` | Identity `RequireUniqueEmail = true` | `OrganizationId` → `Organizations`: **`SetNull`** |
> | **`Organizations`** | `OrganizationId` (PK), `Name` (150), `ShortCode` (24), `Description` (1000), `ContactEmail` (256), `Status` (32), `CreatedAtUtc` | `UNIQUE (ShortCode)` | Referenced by `AspNetUsers` (`SetNull`) & `Events` (`Restrict`) |
> | **`Events`** | `EventId` (PK), `OrganizationId` (FK), `CreatedByUserId` (FK), `Title` (200), `Description` (4000), `Category` (32), `EventType` (32), `StartDateUtc`, `EndDateUtc`, `RegistrationDeadlineUtc`, `Venue` (250), `VenueMapUrl` (500), `PosterPath` (300), `Capacity`, `Status` (32), `ReturnReason` (1000, nullable), `CreatedAtUtc`, `UpdatedAtUtc` | `INDEX (Status, StartDateUtc)`, `INDEX (Status, EndDateUtc, StartDateUtc)` | `OrganizationId` → `Organizations`: **`Restrict`**; `CreatedByUserId` → `AspNetUsers`: **`Restrict`** |
> | **`Registrations`** | `RegistrationId` (PK), `UserId` (FK), `EventId` (FK), `RegisteredAtUtc`, `Status` (32), `AttendanceStatus` (32), `CheckedInAtUtc`, `CheckInToken` (64) | `UNIQUE (UserId, EventId)`, `UNIQUE (CheckInToken)`, `INDEX (EventId, Status)` | `UserId` → `AspNetUsers`: **`Restrict`**; `EventId` → `Events`: **`Cascade`** |
> | **`Bookmarks`** | `BookmarkId` (PK), `UserId` (FK), `EventId` (FK), `CreatedAtUtc` | `UNIQUE (UserId, EventId)` | `UserId` → `AspNetUsers`: **`Restrict`**; `EventId` → `Events`: **`Cascade`** |
>
> **Migrations (`src/CCIScovery.Web/Data/Migrations/`):** `20261127082544_InitialCreate` → `20261205083944_AddDiscoveryAndRegistrationCompositeIndexes` → `20261212024007_AddEventPosterPath` → `20261217050420_AddEventReturnReason`.
> **Schema lock & ownership:** **Charles Galano** owns schema evolution (coordinated with **Alex Berin**) and Azure SQL Database. The 5-table MVP baseline is **locked**—do not add tables or columns unilaterally (`ReturnReason` was explicitly approved as a nullable `nvarchar(1000)` column on `Events`).

---

CCIScovery uses **Entity Framework Core 10 (Code-First)** targeting **Microsoft SQL Server** (**Azure SQL Database** in cloud production, **SQL Server LocalDB** for local development and offline fallback; relational SQLite in `Testing`) via `AppDbContext : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>`. All entity configurations are defined in `OnModelCreating` inside [`src/CCIScovery.Web/Data/AppDbContext.cs`](../src/CCIScovery.Web/Data/AppDbContext.cs).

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
        string ReturnReason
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

> **Runtime uploads (`PosterStorage`, `ProfileImages` & `BlobUploadStore`):** Event posters (`/uploads/posters/<guid>.<ext>`), organization logos (`org-{id}.image`), and student profile photos (`student-{id}.image`) are never stored as SQL `varbinary` blobs. In cloud production (`Uploads:BlobConnectionString` set), they persist in a private Azure Blob Storage container (`uploads`, Free Tier LRS Hot) via `BlobUploadStore` with a bounded 48 MB in-memory cache; locally and in tests, they fall back automatically to disk (`wwwroot/uploads/posters/` and `App_Data/profiles/`), keeping the 5-table baseline schema unchanged.

## Core constraints, enums, and delete rules

All domain enums (`OrganizationStatus`, `EventCategory`, `EventType`, `EventStatus`, `RegistrationStatus`, `AttendanceStatus`) are persisted as `nvarchar(32)` strings via `.HasConversion<string>().HasMaxLength(32)` so database values stay human-readable and resilient to enum reordering.

| Table | Constraint / Index | Purpose |
| --- | --- | --- |
| `Registrations` | `UNIQUE (UserId, EventId)` | Enforces the brief's rule preventing duplicate event registrations at the SQL layer |
| `Registrations` | `UNIQUE (CheckInToken)` | Guarantees every event attendance QR token maps to exactly one registration |
| `Registrations` | `INDEX (EventId, Status)` | Speeds up SQL projections counting confirmed registrations per event |
| `Bookmarks` | `UNIQUE (UserId, EventId)` | Prevents duplicate bookmarks for the same student and event |
| `Organizations` | `UNIQUE (ShortCode)` | Keeps organization badges (`AWSCC`, `GDG`, `ASCII`, etc.) unambiguous |
| `Events` | `INDEX (Status, StartDateUtc)` | Speeds up public discovery queries filtering `Status = 'Approved'` ordered by start time |
| `Events` | `INDEX (Status, EndDateUtc, StartDateUtc)` | Speeds up upcoming/past approved event discovery, organization feeds, and admin moderation counts |

Foreign-key delete behaviors are explicitly chosen in `AppDbContext.OnModelCreating` to avoid SQL Server multiple cascade path errors:

- `AspNetUsers.OrganizationId → Organizations.OrganizationId`: `DeleteBehavior.SetNull`
- `Events.OrganizationId → Organizations.OrganizationId`: `DeleteBehavior.Restrict`
- `Events.CreatedByUserId → AspNetUsers.Id`: `DeleteBehavior.Restrict`
- `Registrations.UserId → AspNetUsers.Id`: `DeleteBehavior.Restrict`
- `Registrations.EventId → Events.EventId`: `DeleteBehavior.Cascade`
- `Bookmarks.UserId → AspNetUsers.Id`: `DeleteBehavior.Restrict`
- `Bookmarks.EventId → Events.EventId`: `DeleteBehavior.Cascade`

## EF Core Code-First migrations

| Migration ID | Summary | File |
| --- | --- | --- |
| `20261127082544_InitialCreate` | Creates Identity tables + `Organizations`, `Events`, `Registrations`, `Bookmarks` with baseline keys, unique indexes, and delete rules | [`20261127082544_InitialCreate.cs`](../src/CCIScovery.Web/Data/Migrations/20261127082544_InitialCreate.cs) |
| `20261205083944_AddDiscoveryAndRegistrationCompositeIndexes` | Replaces `IX_Registrations_EventId` with `IX_Registrations_EventId_Status` and adds `IX_Events_Status_EndDateUtc_StartDateUtc` | [`20261205083944_AddDiscoveryAndRegistrationCompositeIndexes.cs`](../src/CCIScovery.Web/Data/Migrations/20261205083944_AddDiscoveryAndRegistrationCompositeIndexes.cs) |
| `20261212024007_AddEventPosterPath` | Adds nullable `PosterPath` (`nvarchar(300)`) to `Events` | [`20261212024007_AddEventPosterPath.cs`](../src/CCIScovery.Web/Data/Migrations/20261212024007_AddEventPosterPath.cs) |
| `20261217050420_AddEventReturnReason` | Adds nullable `ReturnReason` (`nvarchar(1000)`) to `Events` | [`20261217050420_AddEventReturnReason.cs`](../src/CCIScovery.Web/Data/Migrations/20261217050420_AddEventReturnReason.cs) |

## Seeded local development & cloud bootstrap data

When `ASPNETCORE_ENVIRONMENT=Development` (or `Testing`) and `Database:SeedDemoData=true`, `DemoDataSeeder.SeedAsync` idempotently creates:

- **3 roles (`EnsureRolesAsync`, always ensured on startup):** `Student`, `Organization`, `Administrator`.
- **8 CCIS organizations (`EnsureOrganizationsAsync`):** `AWSCC`, `GDG`, `ASCII`, `IBITS`, `TPG`, `MCC`, `JBECP` (`Verified`), and `CNCP` (`Pending`).
- **3 demo accounts:** `admin@cciscovery.local` (`Admin@123!`), `org.awscc@cciscovery.local` (`OrgRep@123!`, linked to `AWSCC`), and `student@cciscovery.local` (`Student@123!`).
- **8 sample events + 4 student registrations:** 7 `Approved` events, including the 2 today check-in events (`"AWS Cloud Live Check-In Jam"` and `"GDG Evening Dev Mixer"`) that re-date on startup and keep registration open until they end. They span varied categories/types (including `"Code for Campus Mini Hackathon"` with `Capacity = 1` and `"AWS Cloud Practitioner Study Jam"`), plus 1 `PendingApproval` event (`"MCC Game Dev Night (Pending Review)"`) verifying unapproved events stay hidden from public discovery. `student@cciscovery.local` receives 1 confirmed registration for each of `"AWS Cloud Practitioner Study Jam"`, `"Code for Campus Mini Hackathon"` (filling the capacity-1 hackathon), and the 2 today check-in events.

In cloud `Production` (Azure App Service + Azure SQL Database), `Database:SeedDemoData` is ignored/refused by `DatabaseInitializer`. Instead, setting `Database__SeedOrganizations=true` populates the 8 canonical CCIS organizations without demo credentials, `Database__BootstrapAdminEmail` + `Database__BootstrapAdminPassword` create the initial `Administrator` account (`EnsureBootstrapAdminAsync`), and optional `Database__SeedSampleEvents=true` seeds 8 showcase events (including 2 today check-in events re-dated on startup, with registration open until they end) using that bootstrap administrator (`EnsureSampleEventsAsync`, where the hackathon uses `Capacity = 50`; see [`azure-deployment.md`](azure-deployment.md)).
