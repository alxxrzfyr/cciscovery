using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed class BookmarksTests : IDisposable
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

    private const string AwsEvent = "AWS Cloud Practitioner Study Jam";
    private const string AiEvent = "Build with AI Workshop";

    [Test]
    public async Task Student_can_bookmark_an_event_and_remove_it_from_my_bookmarks()
    {
        using var client = _factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var eventId = await EventIdAsync(_factory.Services, AwsEvent);

        using var added = await client.PostFormAsync(
            "/Bookmarks/Toggle",
            ToggleFields(eventId, "https://example.test/"),
            "/Events"
        );
        Assert.That(added.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(added.Headers.Location!.OriginalString, Is.EqualTo("/Bookmarks/Mine"));

        var list = await client.GetStringAsync("/Bookmarks/Mine");
        Assert.That(list, Does.Contain(AwsEvent));
        Assert.That(list, Does.Contain("39 of 40 seats left"));
        Assert.That(list, Does.Contain("Event bookmarked."));
        Assert.That(list, Does.Contain("action=\"/Bookmarks/Toggle\""));
        Assert.That(list, Does.Contain($"name=\"eventId\" value=\"{eventId}\""));

        using var removed = await client.PostFormAsync(
            "/Bookmarks/Toggle",
            ToggleFields(eventId, "/Bookmarks/Mine?page=1"),
            "/Bookmarks/Mine"
        );
        Assert.That(removed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(removed.Headers.Location!.OriginalString, Is.EqualTo("/Bookmarks/Mine?page=1"));
        list = await client.GetStringAsync(removed.Headers.Location);
        Assert.That(list, Does.Contain("Bookmark removed."));
        Assert.That(list, Does.Contain("You have no bookmarks."));
    }

    [Test]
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
        Assert.That(list, Does.Contain(AwsEvent));
        Assert.That(list, Does.Contain(AiEvent));
        Assert.That(
            list.IndexOf(AwsEvent, StringComparison.Ordinal) < list.IndexOf(AiEvent, StringComparison.Ordinal),
            Is.True
        );
        Assert.That(list, Does.Not.Contain(DemoDataSeeder.PendingEventTitle));
        Assert.That(list, Does.Not.Contain(DemoDataSeeder.FullEventTitle));
    }

    [Test]
    public async Task Bookmark_actions_require_student_access_and_toggle_requires_antiforgery()
    {
        using var anonymous = _factory.CreateNoRedirectClient();
        var eventId = await EventIdAsync(_factory.Services, AwsEvent);
        using var anonymousMine = await anonymous.GetAsync("/Bookmarks/Mine");
        using var anonymousToggle = await anonymous.PostFormAsync("/Bookmarks/Toggle", ToggleFields(eventId));
        Assert.That(anonymousMine.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(anonymousToggle.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(anonymousMine.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));
        Assert.That(anonymousToggle.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        using var organizer = _factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var organizerMine = await organizer.GetAsync("/Bookmarks/Mine");
        using var organizerToggle = await organizer.PostFormAsync(
            "/Bookmarks/Toggle",
            ToggleFields(eventId),
            "/Organizations/Manage"
        );
        Assert.That(organizerMine.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(organizerToggle.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(organizerMine.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
        Assert.That(organizerToggle.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        using var student = _factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var missingToken = await student.PostFormAsync("/Bookmarks/Toggle", ToggleFields(eventId));
        Assert.That(missingToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Toggle_rejects_unapproved_and_unknown_events()
    {
        using var student = _factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var pendingEvent = await EventIdAsync(_factory.Services, DemoDataSeeder.PendingEventTitle);
        using var pending = await student.PostFormAsync("/Bookmarks/Toggle", ToggleFields(pendingEvent), "/Events");
        using var unknown = await student.PostFormAsync("/Bookmarks/Toggle", ToggleFields(int.MaxValue), "/Events");
        Assert.That(pending.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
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
        using var result = await client.PostFormAsync("/Bookmarks/Toggle", ToggleFields(eventId), "/Events");
        Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(
            await client.GetStringAsync(result.Headers.Location),
            Does.Contain("This event is already bookmarked.")
        );

        using var scope = isolated.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(await db.Bookmarks.CountAsync(b => b.EventId == eventId), Is.EqualTo(1));
    }

    [Test]
    public async Task Schedule_merges_owned_upcoming_events_and_displays_only_real_conflicts()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        using var student = isolated.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var studentId = await UserIdAsync(db, DemoDataSeeder.StudentEmail);
            var otherUserId = await UserIdAsync(db, DemoDataSeeder.OrganizerEmail);
            await db.Registrations.Where(r => r.UserId == studentId).ExecuteDeleteAsync();
            var sample = await db.Events.AsNoTracking().SingleAsync(e => e.Title == AwsEvent);
            var start = DateTime.UtcNow.AddDays(2);
            var both = ScheduleEvent(sample, "Saved workshop", start);
            var bookmarked = ScheduleEvent(sample, "Overlap workshop", start.AddMinutes(30));
            var registered = ScheduleEvent(sample, "Adjacent workshop", start.AddHours(1.5));
            var past = ScheduleEvent(sample, "Past workshop", start.AddDays(-3));
            var cancelled = ScheduleEvent(sample, "Cancelled registration workshop", start);
            var pending = ScheduleEvent(sample, "Pending workshop", start);
            pending.Status = EventStatus.PendingApproval;
            var other = ScheduleEvent(sample, "Other user's workshop", start);

            db.Bookmarks.AddRange(
                new Bookmark { Event = bookmarked, UserId = studentId },
                new Bookmark { Event = both, UserId = studentId },
                new Bookmark { Event = past, UserId = studentId },
                new Bookmark { Event = pending, UserId = studentId },
                new Bookmark { Event = other, UserId = otherUserId }
            );
            db.Registrations.AddRange(
                ScheduleRegistration(registered, studentId),
                ScheduleRegistration(both, studentId),
                ScheduleRegistration(cancelled, studentId, RegistrationStatus.Cancelled),
                ScheduleRegistration(other, otherUserId)
            );
            await db.SaveChangesAsync();
        }

        var html = await student.GetStringAsync("/Schedule");
        Assert.That(html, Does.Contain("Registered and bookmarked"));
        Assert.That(html, Does.Contain("<p>Bookmarked</p>"));
        Assert.That(html, Does.Contain("<p>Registered</p>"));
        Assert.That(html, Does.Contain("Time conflict with: Saved workshop"));
        Assert.That(html, Does.Contain("Time conflict with: Overlap workshop"));
        Assert.That(html, Does.Not.Contain("Time conflict with: Adjacent workshop"));
        Assert.That(html, Does.Not.Contain("Past workshop"));
        Assert.That(html, Does.Not.Contain("Cancelled registration workshop"));
        Assert.That(html, Does.Not.Contain("Pending workshop"));
        Assert.That(html, Does.Not.Contain("Other user"));
        Assert.That(html.Split("Time conflict with:", StringSplitOptions.None).Length - 1, Is.EqualTo(2));

        var savedHeading = html.IndexOf(">Saved workshop</a>", StringComparison.Ordinal);
        var overlapHeading = html.IndexOf(">Overlap workshop</a>", StringComparison.Ordinal);
        var adjacentHeading = html.IndexOf(">Adjacent workshop</a>", StringComparison.Ordinal);
        Assert.That(savedHeading, Is.GreaterThanOrEqualTo(0));
        Assert.That(savedHeading, Is.LessThan(overlapHeading));
        Assert.That(overlapHeading, Is.LessThan(adjacentHeading));
        Assert.That(html.LastIndexOf(">Saved workshop</a>", StringComparison.Ordinal), Is.EqualTo(savedHeading));
    }

    [Test]
    public async Task Schedule_navigation_keeps_conflicts_between_events_on_adjacent_pages()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        using var student = isolated.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var studentId = await UserIdAsync(db, DemoDataSeeder.StudentEmail);
            await db.Registrations.Where(r => r.UserId == studentId).ExecuteDeleteAsync();
            var sample = await db.Events.AsNoTracking().SingleAsync(e => e.Title == AwsEvent);
            var start = DateTime.UtcNow.AddDays(2);
            for (var i = 0; i < 13; i++)
            {
                var title = string.Create(CultureInfo.InvariantCulture, $"Schedule page event {i:D2}");
                var evt = ScheduleEvent(sample, title, start.AddHours(i * 2));
                if (i == 11)
                {
                    evt.EndDateUtc = evt.StartDateUtc.AddHours(3);
                }

                db.Bookmarks.Add(new Bookmark { Event = evt, UserId = studentId });
            }

            await db.SaveChangesAsync();
        }

        var firstPage = await student.GetStringAsync("/Schedule");
        Assert.That(firstPage, Does.Contain("Page 1 of 2"));
        Assert.That(firstPage, Does.Contain("href=\"/Schedule?page=2\">Next</a>"));
        Assert.That(firstPage, Does.Contain("Time conflict with: Schedule page event 12"));
        Assert.That(firstPage, Does.Not.Contain(">Schedule page event 12</a>"));
        var secondPage = await student.GetStringAsync("/Schedule?page=2");
        Assert.That(secondPage, Does.Contain("Page 2 of 2"));
        Assert.That(secondPage, Does.Contain("href=\"/Schedule?page=1\">Previous</a>"));
        Assert.That(secondPage, Does.Contain(">Schedule page event 12</a>"));
        Assert.That(secondPage, Does.Contain("Time conflict with: Schedule page event 11"));
    }

    [Test]
    public async Task Schedule_requires_student_access_and_handles_an_empty_schedule()
    {
        using var anonymous = _factory.CreateNoRedirectClient();
        using var anonymousResponse = await anonymous.GetAsync("/Schedule");
        Assert.That(anonymousResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(anonymousResponse.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        using var organizer = _factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var organizerResponse = await organizer.GetAsync("/Schedule");
        Assert.That(organizerResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(organizerResponse.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        using var student = _factory.CreateNoRedirectClient();
        using var signedUp = await student.PostFormAsync(
            "/Auth/Register",
            new Dictionary<string, string>
            {
                ["FullName"] = "Student With Empty Schedule",
                ["Email"] = "schedule.student@example.test",
                ["Password"] = "Valid@Pass1",
                ["ConfirmPassword"] = "Valid@Pass1",
                ["AcceptTerms"] = "true",
            },
            "/Auth/Register"
        );
        Assert.That(signedUp.IssuedAuthCookie(), Is.True);
        Assert.That(
            await student.GetStringAsync("/Schedule"),
            Does.Contain("You have no upcoming bookmarked events or confirmed registrations.")
        );
    }

    [Test]
    public async Task Schedule_shows_ongoing_event_and_detects_conflict_with_overlapping_upcoming_event()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        using var student = isolated.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var studentId = await UserIdAsync(db, DemoDataSeeder.StudentEmail);
            await db.Registrations.Where(r => r.UserId == studentId).ExecuteDeleteAsync();
            var sample = await db.Events.AsNoTracking().SingleAsync(e => e.Title == AwsEvent);
            var now = DateTime.UtcNow;

            var ongoing = ScheduleEvent(sample, "Ongoing workshop", now.AddMinutes(-30));
            ongoing.EndDateUtc = now.AddHours(2);

            var overlapping = ScheduleEvent(sample, "Overlapping upcoming workshop", now.AddMinutes(30));
            overlapping.EndDateUtc = now.AddHours(2.5);

            db.Registrations.Add(ScheduleRegistration(ongoing, studentId));
            db.Bookmarks.Add(new Bookmark { Event = overlapping, UserId = studentId });
            await db.SaveChangesAsync();
        }

        var html = await student.GetStringAsync("/Schedule");
        Assert.That(html, Does.Contain(">Ongoing workshop</a>"));
        Assert.That(html, Does.Contain(">Overlapping upcoming workshop</a>"));
        Assert.That(html, Does.Contain("Time conflict with: Overlapping upcoming workshop"));
        Assert.That(html, Does.Contain("Time conflict with: Ongoing workshop"));
    }

    [Test]
    public async Task Toggle_rejects_adding_bookmark_for_ended_event_but_allows_removing_existing_bookmark()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        using var student = isolated.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        int studentId;
        int unbookmarkedEndedId;
        int bookmarkedEndedId;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            studentId = await UserIdAsync(db, DemoDataSeeder.StudentEmail);
            var sample = await db.Events.AsNoTracking().SingleAsync(e => e.Title == AwsEvent);
            var endedStart = DateTime.UtcNow.AddDays(-2);

            var unbookmarkedEnded = ScheduleEvent(sample, "Ended Unbookmarked Event", endedStart);
            var bookmarkedEnded = ScheduleEvent(sample, "Ended Bookmarked Event", endedStart);

            db.Events.Add(unbookmarkedEnded);
            db.Bookmarks.Add(new Bookmark { Event = bookmarkedEnded, UserId = studentId });
            await db.SaveChangesAsync();

            unbookmarkedEndedId = unbookmarkedEnded.EventId;
            bookmarkedEndedId = bookmarkedEnded.EventId;
        }

        using var addResponse = await student.PostFormAsync(
            "/Bookmarks/Toggle",
            ToggleFields(unbookmarkedEndedId, "/Bookmarks/Mine"),
            "/Events"
        );
        Assert.That(addResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(addResponse.Headers.Location!.OriginalString, Is.EqualTo("/Bookmarks/Mine"));
        var afterAdd = await student.GetStringAsync("/Bookmarks/Mine");
        Assert.That(afterAdd, Does.Contain("Past events cannot be bookmarked."));

        using var removeResponse = await student.PostFormAsync(
            "/Bookmarks/Toggle",
            ToggleFields(bookmarkedEndedId, "/Bookmarks/Mine"),
            "/Bookmarks/Mine"
        );
        Assert.That(removeResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(removeResponse.Headers.Location!.OriginalString, Is.EqualTo("/Bookmarks/Mine"));
        var afterRemove = await student.GetStringAsync("/Bookmarks/Mine");
        Assert.That(afterRemove, Does.Contain("Bookmark removed."));

        using var verifyScope = isolated.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(
            await verifyDb.Bookmarks.AnyAsync(b => b.UserId == studentId && b.EventId == unbookmarkedEndedId),
            Is.False
        );
        Assert.That(
            await verifyDb.Bookmarks.AnyAsync(b => b.UserId == studentId && b.EventId == bookmarkedEndedId),
            Is.False
        );
    }

    private static Task<int> UserIdAsync(AppDbContext db, string email) =>
        db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();

    private static Event ScheduleEvent(Event sample, string title, DateTime start) =>
        new()
        {
            Title = title,
            Description = sample.Description,
            OrganizationId = sample.OrganizationId,
            CreatedByUserId = sample.CreatedByUserId,
            Category = sample.Category,
            EventType = sample.EventType,
            Venue = sample.Venue,
            Capacity = sample.Capacity,
            Status = EventStatus.Approved,
            StartDateUtc = start,
            EndDateUtc = start.AddHours(1),
            RegistrationDeadlineUtc = start.AddMinutes(-30),
        };

    private static Registration ScheduleRegistration(
        Event evt,
        int userId,
        RegistrationStatus status = RegistrationStatus.Confirmed
    ) =>
        new()
        {
            Event = evt,
            UserId = userId,
            Status = status,
            CheckInToken = RandomNumberGenerator.GetHexString(32),
        };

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
