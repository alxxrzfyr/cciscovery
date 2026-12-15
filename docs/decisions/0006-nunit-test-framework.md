# ADR 0006: Migrate Test Suite to NUnit 4

- **Status:** Accepted
- **Date:** 2026-12-16
- **Deciders:** CCIScovery Team (AppDev Group, COMP 019)

## Context

`tests/CCIScovery.Tests/` originally standardized on xUnit (`2.9.3`) with `IClassFixture<CCIScoveryWebApplicationFactory>` and `WebApplicationFactory<Program>` backed by relational in-memory SQLite (`PRAGMA foreign_keys = ON;`).

The COMP 019 (*Applications Development and Emerging Technologies*) Final Project Grading Rubric specifies **NUnit** with the **Arrange-Act-Assert (AAA)** pattern and **Visual Studio Test Explorer** execution for Part 1 Criterion 4 (*Quality Assurance & Unit Testing*) and Part 2 Criterion 2 (*Technical Mapping to Course Concepts*).

## Decision

Migrate `tests/CCIScovery.Tests/` from xUnit to **NUnit 4** (`NUnit` `4.6.1`, `NUnit3TestAdapter` `6.2.0`, and `NUnit.Analyzers` `4.14.0`, pinned centrally in `Directory.Packages.props`):

- Replace `[Fact]`, `[Theory]`/`[InlineData]`, and `[MemberData]` with `[Test]`, `[TestCase]`, and `[TestCaseSource]` while preserving every test method name, signature, and behavioral assertion.
- Replace `IClassFixture<CCIScoveryWebApplicationFactory>` with `[TestFixture]`, `[OneTimeSetUp]`, `[OneTimeTearDown]`, and `IDisposable` so class-shared SQLite integration hosts keep clean resource lifetimes.
- Preserve fixture-level concurrency via `[assembly: Parallelizable(ParallelScope.Fixtures)]` in `TestAssembly.cs` so independent fixtures run in parallel without cross-test interference inside a fixture.
- Convert assertions to NUnit 4 constraint syntax (`Assert.That(...)`, `Is.*`, `Does.*`, `Has.*`, `Assert.Throws`, `Assert.ThrowsAsync`, `Assert.CatchAsync`) enforced by `NUnit.Analyzers` under `TreatWarningsAsErrors=true`.
- Keep all unit tests explicitly structured into **Arrange**, **Act**, and **Assert** blocks, and keep `src/CCIScovery.Web/` completely unchanged.

## Consequences

- **Positive:** Full compliance with the COMP 019 rubric (`NUnit`, `NUnit3TestAdapter` in Visual Studio Test Explorer, and AAA unit tests) with zero changes to production behavior.
- **Positive:** `NUnit.Analyzers` enforces idiomatic NUnit 4 constraint assertions at compile time under `/warnaserror`.
- **Tradeoff:** Historical ADRs (`0002`, `0005`) and past `CHANGELOG.md` entries remain immutable records referencing xUnit at the time they were written.

## Verification

- `dotnet restore CCIScovery.sln --locked-mode`
- `dotnet list CCIScovery.sln package --vulnerable --include-transitive`
- `dotnet csharpier check .`
- `dotnet build CCIScovery.sln --configuration Release /warnaserror`
- `dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal` (all 270 tests pass under NUnit Adapter)
- `node scripts/verify-docs.mjs`
