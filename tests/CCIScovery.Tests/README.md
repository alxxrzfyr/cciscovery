# CCIScovery Test Suite

Automated xUnit tests covering pure domain logic (`Unit/`) and real end-to-end HTTP + database behavior (`Integration/`).

## How tests run

```powershell
# From repository root (cciscovery/)
dotnet test CCIScovery.sln --configuration Release --verbosity normal

# Only unit tests
dotnet test tests/CCIScovery.Tests/CCIScovery.Tests.csproj --configuration Release --filter "FullyQualifiedName~CCIScovery.Tests.Unit"

# Only integration tests
dotnet test tests/CCIScovery.Tests/CCIScovery.Tests.csproj --configuration Release --filter "FullyQualifiedName~CCIScovery.Tests.Integration"
```

## Architecture of the test host

- `Infrastructure/CCIScoveryWebApplicationFactory.cs` boots the real ASP.NET Core `Program` in the `Testing` environment with an isolated in-memory **SQLite** database and `PRAGMA foreign_keys = ON;`.
- Using relational SQLite (rather than EF Core InMemory) enforces real SQL `UNIQUE` indexes (`Registrations(UserId, EventId)`, `Bookmarks(UserId, EventId)`, `Registrations(CheckInToken)`) and foreign keys while running in seconds on both Windows and Linux CI.
- File logging is disabled (`Logging:DisableFileSink=true`) during tests so running `dotnet test` never writes into `logs/`.
- `CCIScoveryWebApplicationFactory.CreateUnseeded()` spins up a host with `Database:SeedDemoData=false` so tests can prove Production-like role initialization works without demo data.

## Writing tests for a new feature

1. Put pure business calculations in `Unit/` without touching `AppDbContext`.
2. Put controller, authorization, antiforgery, and SQL constraint behavior in `Integration/` using `IClassFixture<CCIScoveryWebApplicationFactory>` and `HttpClientExtensions` (`LoginAsync`, `PostFormAsync`, `GetAntiforgeryTokenAsync`).
3. Always cover four paths per feature: happy path, unauthenticated/wrong-role denial, missing/invalid input, and duplicate or boundary conditions.
4. Always dispose `IServiceScope` with `using var scope = factory.Services.CreateScope();` when inspecting `AppDbContext` directly.
