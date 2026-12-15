using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

/// <summary>These tests prove the database engine itself rejects bad rows, not just application code.</summary>
[TestFixture]
public sealed class DatabaseConstraintsTests : IDisposable
{
    private CCIScoveryWebApplicationFactory _factory = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CCIScoveryWebApplicationFactory();

    [OneTimeTearDown]
    public void OneTimeTearDown() => Dispose();

    public void Dispose()
    {
        if (_factory is not null)
        {
            _factory.Dispose();
            _factory = null!;
        }
    }

    private async Task<(int studentId, Event approvedWithRegistration, Event otherApproved)> LoadSeedAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var studentId = await db
            .Users.Where(u => u.Email == DemoDataSeeder.StudentEmail)
            .Select(u => u.Id)
            .SingleAsync();
        var registered = await db.Events.SingleAsync(e => e.Title == "AWS Cloud Practitioner Study Jam");
        var other = await db.Events.SingleAsync(e => e.Title == "Web Security Tech Talk");
        return (studentId, registered, other);
    }

    [Test]
    public async Task Second_registration_for_same_user_and_event_is_rejected()
    {
        var (studentId, registered, _) = await LoadSeedAsync();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var before = await db.Registrations.CountAsync();

        db.Registrations.Add(
            new Registration
            {
                UserId = studentId,
                EventId = registered.EventId,
                CheckInToken = Guid.NewGuid().ToString("N"),
            }
        );

        Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        using var verifyScope = _factory.Services.CreateScope();
        var verify = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(await verify.Registrations.CountAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task Second_bookmark_for_same_user_and_event_is_rejected()
    {
        var (studentId, _, other) = await LoadSeedAsync();
        using (var firstScope = _factory.Services.CreateScope())
        {
            var first = firstScope.ServiceProvider.GetRequiredService<AppDbContext>();
            first.Bookmarks.Add(new Bookmark { UserId = studentId, EventId = other.EventId });
            await first.SaveChangesAsync();
        }

        using var secondScope = _factory.Services.CreateScope();
        var second = secondScope.ServiceProvider.GetRequiredService<AppDbContext>();
        second.Bookmarks.Add(new Bookmark { UserId = studentId, EventId = other.EventId });

        Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());
    }

    [Test]
    public async Task Duplicate_check_in_token_is_rejected()
    {
        var (studentId, registered, other) = await LoadSeedAsync();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var existingToken = await db
            .Registrations.Where(r => r.EventId == registered.EventId)
            .Select(r => r.CheckInToken)
            .SingleAsync();

        db.Registrations.Add(
            new Registration
            {
                UserId = studentId,
                EventId = other.EventId,
                CheckInToken = existingToken,
            }
        );

        Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Test]
    public async Task Registration_for_a_missing_event_is_rejected_by_the_foreign_key()
    {
        var (studentId, _, _) = await LoadSeedAsync();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        db.Registrations.Add(
            new Registration
            {
                UserId = studentId,
                EventId = 987654,
                CheckInToken = Guid.NewGuid().ToString("N"),
            }
        );

        Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Test]
    public async Task Seed_data_contains_the_three_roles_and_a_pending_event_that_is_not_approved()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.That(await db.Roles.CountAsync(), Is.EqualTo(AppRoles.All.Length));
        Assert.That(
            (await db.Events.SingleAsync(e => e.Title == DemoDataSeeder.PendingEventTitle)).Status,
            Is.EqualTo(EventStatus.PendingApproval)
        );
    }
}
