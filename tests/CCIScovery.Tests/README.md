# CCIScovery Test Suite

> **At a Glance — NUnit 4 Suite (`312` Tests Total)**
>
> | Category | Directory | Files | Tests | What It Covers |
> | --- | --- | --- | --- | --- |
> | **Unit Tests** | `tests/CCIScovery.Tests/Unit/` | **7** | **62** | Pure domain logic, time conversion, check-in window/grace period, token alphabet, capacity, conflict detection, live tracker, blob store config |
> | **Integration Tests** | `tests/CCIScovery.Tests/Integration/` | **18** | **250** | Real ASP.NET Core MVC pipeline, RBAC, antiforgery, SQLite FK/`UNIQUE` constraints, uploads, SSE, health, scanner/manual-close flows, demo re-seeding |
> | **Total** | `tests/CCIScovery.Tests/` | **25** | **312** | Run in Visual Studio Test Explorer or via `dotnet test` ([ADR 0006](../../docs/decisions/0006-nunit-test-framework.md)) |

---

Automated **NUnit 4** tests (`NUnit`, `NUnit3TestAdapter`, `NUnit.Analyzers`) following the **Arrange-Act-Assert (AAA)** pattern and running fixtures in parallel via `[assembly: Parallelizable(ParallelScope.Fixtures)]` in [`TestAssembly.cs`](TestAssembly.cs).

## How to run tests

### CLI (PowerShell from repository root `cciscovery/`)

```powershell
# Full suite (Release, matching CI)
dotnet test CCIScovery.sln --configuration Release --verbosity normal

# Unit tests only (62 tests)
dotnet test tests/CCIScovery.Tests/CCIScovery.Tests.csproj --configuration Release --filter "FullyQualifiedName~CCIScovery.Tests.Unit"

# Integration tests only (250 tests)
dotnet test tests/CCIScovery.Tests/CCIScovery.Tests.csproj --configuration Release --filter "FullyQualifiedName~CCIScovery.Tests.Integration"
```

### Visual Studio Test Explorer

1. Open `CCIScovery.sln` in Visual Studio.
2. Open **Test → Test Explorer** (`Ctrl+E, T`).
3. Click **Run All Tests** (discovered automatically via `NUnit3TestAdapter`) or filter by `CCIScovery.Tests.Unit` / `CCIScovery.Tests.Integration`.

---

## NUnit 4 conventions & test host architecture

- **Fixture parallelism:** [`TestAssembly.cs`](TestAssembly.cs) sets `[assembly: Parallelizable(ParallelScope.Fixtures)]` so independent `[TestFixture]` classes run concurrently while tests inside a single fixture stay isolated.
- **Attributes used:**
  - `[TestFixture]` on `sealed` test classes.
  - `[Test]` for single-case tests, `[TestCase(...)]` for inline parameterized cases, and `[TestCaseSource(nameof(...))]` for structured/complex datasets (e.g., `ModelAndHelperTests.cs`, `PosterUploadTests.cs`).
  - `[OneTimeSetUp]` / `[OneTimeTearDown]` paired with `IDisposable` when a fixture shares a `CCIScoveryWebApplicationFactory` instance (e.g., `AttendanceTests`, `AuthAndRbacTests`, `BookmarksTests`, `DatabaseConstraintsTests`, `EventDiscoveryTests`, `HealthEndpointTests`, `InfoPagesTests`, `RegistrationsTests`).
- **Arrange-Act-Assert (AAA):** Every test separates setup (`// Arrange`), execution (`// Act`), and NUnit constraint assertions (`Assert.That(..., Is.EqualTo(...))` / `Does.Contain(...)`).
- **Real relational test host ([`Infrastructure/CCIScoveryWebApplicationFactory.cs`](Infrastructure/CCIScoveryWebApplicationFactory.cs)):**
  - Boots the real ASP.NET Core `Program` in the `Testing` environment with an isolated in-memory **SQLite** database and `PRAGMA foreign_keys = ON;`.
  - Enforces real SQL `UNIQUE` indexes (`Registrations(UserId, EventId)`, `Bookmarks(UserId, EventId)`, `Registrations(CheckInToken)`, `Organizations(ShortCode)`) and foreign keys while running in seconds on Windows and Linux CI.
  - Disables file logging (`Logging:DisableFileSink=true`) so `dotnet test` never writes into `logs/`.
  - Provides `CCIScoveryWebApplicationFactory.CreateUnseeded()` (`Database:SeedDemoData=false`) to verify Production-like startup and role initialization without demo passwords.

---

## Test inventory

### Unit tests (`Unit/`, 7 files — 62 tests)

- `AttendanceWindowTests.cs` — 2-hour pre-start check-in window, post-end grace period, boundary clamping, check-in type support, and 6-character unambiguous token alphabet.
- `BlobUploadStoreTests.cs` — container name normalization, disabled-mode guard, malformed connection string fallback, and Azure Blob configuration behavior.
- `EventCapacityCalculatorTests.cs` — remaining-seat clamping and registration deadline/status/capacity open checks.
- `LiveUpdateTrackerTests.cs` — role-scoped/user-scoped version increments and async change notifications.
- `ModelAndHelperTests.cs` — enum display `.Label()` formatting, entity normalization, and helper invariants.
- `PhilippineTimeTests.cs` — fixed UTC+8 conversion, year rollovers, and `DateTime.MinValue`/`MaxValue` clamping.
- `ScheduleConflictDetectorTests.cs` — interval overlap detection and adjacent boundary handling (`end == start`).

### Integration tests (`Integration/`, 18 files — 250 tests)

- `AdminTests.cs` — dashboard counts, pending/approved event moderation, return reason persistence, org verify/reject/restore, user role updates, self-demotion & last-admin guards.
- `AttendanceTests.cs` — QR ticket rendering, token check-in (`Present`), duplicate scan idempotency and first check-in time, distinct invalid/wrong-event/cancelled/unknown states, post-end grace, manual close/reopen, scanner-card markup, online exclusion, and cross-student/cross-org isolation.
- `AuthAndRbacTests.cs` — login, student registration, lockout/generic errors, role policies (`403` / `/Auth/Login` redirect), logout & security-stamp revocation.
- `BookmarksTests.cs` — bookmark toggle, `My Bookmarks`, `/Schedule` conflict detection, past/unapproved event rejection.
- `CloudReadinessTests.cs` — production config guards, `WEBSITE_HOSTNAME` host-filtering auto-allow, `EnsureBootstrapAdminAsync`, `EnsureOrganizationsAsync`, `EnsureSampleEventsAsync`, `Logging:DisableFileSink`.
- `DatabaseConstraintsTests.cs` — SQL-layer `UNIQUE` constraints (`(UserId, EventId)`, `CheckInToken`, `ShortCode`) and foreign-key delete rules.
- `DemoSeederTests.cs` — demo event/registration seeding invariants, idempotent re-seeding of the two exact today demo events only (including the production sample-event seeder), registration for those events staying open until they end, PHT rollover behavior, and `SeedDemoData=false` gating.
- `EventDiscoveryTests.cs` — search, org/category/type/date filters, pagination, student status hooks, unapproved/past event hiding.
- `EventLifecycleIntegrationTests.cs` — end-to-end Draft → PendingApproval → Approved → Registration → Cancellation → Attendance flow.
- `HealthEndpointTests.cs` — `/health` JSON payload (`status`, `database`) and rate limiting.
- `InfoPagesTests.cs` — `/Info/Privacy`, `/Info/Terms`, `/Info/Faq`, `/Info/Accessibility`, `/sitemap.xml`.
- `LiveUpdatesTests.cs` — `/live/version`, SSE `/live/stream`, and role-scoped PII-free `/live/notifications`.
- `OrganizationRegistrationAndFeedTests.cs` — `/Auth/RegisterOrganization`, atomic rollback on failure, pending/suspended workspace states, public `/Organizations/{id}` feed & `/Organizations/{id}/Logo`.
- `OrganizationsTests.cs` — organizer workspace, Draft create/edit, Submit, Participants roster, profile & logo updates, cross-org isolation.
- `PosterUploadTests.cs` — PNG/JPG/WebP magic-byte & size validation, immutable poster serving, cleanup on replace/remove.
- `ProfileTests.cs` — `/Profile` edit, `/Profile/Photo` upload/remove/ETag `304`, `/Profile/Logos/{id}`.
- `RegistrationsTests.cs` — registration create/cancel, re-registration from `Cancelled`, last-seat race handling, cross-student isolation.
- `SecurityAndRemediationTests.cs` — antiforgery, open-redirect blocking, `https://` map link validation, security headers, rate limits, suspended org hiding.

---

## Writing tests for a new polish or fix

1. Put pure business calculations in `Unit/` without touching `AppDbContext`.
2. Put controller, authorization, antiforgery, and SQL constraint behavior in `Integration/` using `[TestFixture]`, `[OneTimeSetUp]`/`[OneTimeTearDown]` + `IDisposable` around `CCIScoveryWebApplicationFactory` (or a per-test `using var factory = new CCIScoveryWebApplicationFactory()`), and [`Infrastructure/HttpClientExtensions.cs`](Infrastructure/HttpClientExtensions.cs) (`LoginAsync`, `PostFormAsync`, `GetAntiforgeryTokenAsync`).
3. Cover four paths per feature: happy path, unauthenticated/wrong-role denial, missing/invalid input, and duplicate or boundary conditions.
4. Dispose `IServiceScope` with `using var scope = factory.Services.CreateScope();` whenever inspecting `AppDbContext` directly.
