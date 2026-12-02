using System.Globalization;
using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class BookmarksTests(CCIScoveryWebApplicationFactory factory)
    : IClassFixture<CCIScoveryWebApplicationFactory>
{
    private const string AwsEvent = "AWS Cloud Practitioner Study Jam";
    private const string AiEvent = "Build with AI Workshop";

    [Fact]
    public async Task Student_can_bookmark_an_event_and_remove_it_from_my_bookmarks()
    {
        using var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var eventId = await EventIdAsync(factory.Services, AwsEvent);

        using var added = await client.PostFormAsync(
            "/Bookmarks/Toggle",
            ToggleFields(eventId, "https://example.test/"),
            "/Auth/Login"
        );
        Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        Assert.Equal("/Bookmarks/Mine", added.Headers.Location!.OriginalString);

        var list = await client.GetStringAsync("/Bookmarks/Mine");
        Assert.Contains(AwsEvent, list);
        Assert.Contains("39 of 40 seats left", list);
        Assert.Contains("Event bookmarked.", list);
        Assert.Contains("action=\"/Bookmarks/Toggle\"", list);
        Assert.Contains($"name=\"eventId\" value=\"{eventId}\"", list);

        using var removed = await client.PostFormAsync(
            "/Bookmarks/Toggle",
            ToggleFields(eventId, "/Bookmarks/Mine?page=1"),
            "/Bookmarks/Mine"
        );
        Assert.Equal(HttpStatusCode.Redirect, removed.StatusCode);
        Assert.Equal("/Bookmarks/Mine?page=1", removed.Headers.Location!.OriginalString);
        list = await client.GetStringAsync(removed.Headers.Location);
        Assert.Contains("Bookmark removed.", list);
        Assert.Contains("You have no bookmarks.", list);
    }

    [Fact]
    public async Task Mine_lists_only_the_students_approved_bookmarks_in_event_start_order()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        using var client = isolated.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var studentId = await db
                .Users.Where(u => u.Email == DemoDataSeeder.StudentEmail)
                .Select(u => u.Id)
                .SingleAsync();
            var otherUserId = await db
                .Users.Where(u => u.Email == DemoDataSeeder.OrganizerEmail)
                .Select(u => u.Id)
                .SingleAsync();
            var events = await db.Events.ToDictionaryAsync(e => e.Title, e => e.EventId);
            db.Bookmarks.AddRange(
                new Bookmark { EventId = events[AiEvent], UserId = studentId },
                new Bookmark { EventId = events[AwsEvent], UserId = studentId },
                new Bookmark { EventId = events[DemoDataSeeder.PendingEventTitle], UserId = studentId },
                new Bookmark { EventId = events[DemoDataSeeder.FullEventTitle], UserId = otherUserId }
            );
            await db.SaveChangesAsync();
        }

        var list = await client.GetStringAsync("/Bookmarks/Mine");
        Assert.Contains(AwsEvent, list);
        Assert.Contains(AiEvent, list);
        Assert.True(list.IndexOf(AwsEvent, StringComparison.Ordinal) < list.IndexOf(AiEvent, StringComparison.Ordinal));
        Assert.DoesNotContain(DemoDataSeeder.PendingEventTitle, list);
        Assert.DoesNotContain(DemoDataSeeder.FullEventTitle, list);
    }

    [Fact]
    public async Task Bookmark_actions_require_student_access_and_toggle_requires_antiforgery()
    {
        using var anonymous = factory.CreateNoRedirectClient();
        var eventId = await EventIdAsync(factory.Services, AwsEvent);
        using var anonymousMine = await anonymous.GetAsync("/Bookmarks/Mine");
        using var anonymousToggle = await anonymous.PostFormAsync("/Bookmarks/Toggle", ToggleFields(eventId));
        Assert.Equal(HttpStatusCode.Redirect, anonymousMine.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, anonymousToggle.StatusCode);
        Assert.Contains("/Auth/Login", anonymousMine.Headers.Location!.OriginalString);
        Assert.Contains("/Auth/Login", anonymousToggle.Headers.Location!.OriginalString);

        using var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var organizerMine = await organizer.GetAsync("/Bookmarks/Mine");
        using var organizerToggle = await organizer.PostFormAsync(
            "/Bookmarks/Toggle",
            ToggleFields(eventId),
            "/Auth/Login"
        );
        Assert.Equal(HttpStatusCode.Redirect, organizerMine.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, organizerToggle.StatusCode);
        Assert.Contains("/Auth/AccessDenied", organizerMine.Headers.Location!.OriginalString);
        Assert.Contains("/Auth/AccessDenied", organizerToggle.Headers.Location!.OriginalString);

        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var missingToken = await student.PostFormAsync("/Bookmarks/Toggle", ToggleFields(eventId));
        Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);
    }

    [Fact]
    public async Task Toggle_rejects_unapproved_and_unknown_events()
    {
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var pendingEvent = await EventIdAsync(factory.Services, DemoDataSeeder.PendingEventTitle);
        using var pending = await student.PostFormAsync("/Bookmarks/Toggle", ToggleFields(pendingEvent), "/Auth/Login");
        using var unknown = await student.PostFormAsync("/Bookmarks/Toggle", ToggleFields(int.MaxValue), "/Auth/Login");
        Assert.Equal(HttpStatusCode.NotFound, pending.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Concurrent_bookmark_insert_shows_a_notice_and_keeps_one_row()
    {
        using var parent = new CCIScoveryWebApplicationFactory();
        using var isolated = parent.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.AddDbContext<AppDbContext>(options => options.AddInterceptors(new ConcurrentBookmarkInsert()))
            )
        );
        using var client = isolated.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var eventId = await EventIdAsync(isolated.Services, AwsEvent);
        using var result = await client.PostFormAsync("/Bookmarks/Toggle", ToggleFields(eventId), "/Auth/Login");
        Assert.Equal(HttpStatusCode.Redirect, result.StatusCode);
        Assert.Contains("This event is already bookmarked.", await client.GetStringAsync(result.Headers.Location));

        using var scope = isolated.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.Bookmarks.CountAsync(b => b.EventId == eventId));
    }

    private static async Task<int> EventIdAsync(IServiceProvider services, string title)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Events.Where(e => e.Title == title).Select(e => e.EventId).SingleAsync();
    }

    private static Dictionary<string, string> ToggleFields(int eventId, string returnUrl = "") =>
        new() { ["eventId"] = eventId.ToString(CultureInfo.InvariantCulture), ["returnUrl"] = returnUrl };

    private sealed class ConcurrentBookmarkInsert : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                eventData.Context is AppDbContext db
                && db.ChangeTracker.Entries<Bookmark>().SingleOrDefault(entry => entry.State == EntityState.Added)
                    is { Entity: var bookmark }
            )
            {
                // Model the competing request's committed insert just before EF attempts this insert.
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO Bookmarks (UserId, EventId, CreatedAtUtc) VALUES ({bookmark.UserId}, {bookmark.EventId}, {bookmark.CreatedAtUtc})",
                    cancellationToken
                );
            }

            return result;
        }
    }
}
