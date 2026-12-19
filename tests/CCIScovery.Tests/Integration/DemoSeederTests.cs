using System.Net;
using System.Text.RegularExpressions;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed partial class DemoSeederTests : IDisposable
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

    [GeneratedRegex("^[A-HJKM-NP-Z2-9]{6}$")]
    private static partial Regex CheckInTokenPattern();

    [TestCase("AWSCC", DemoDataSeeder.OrganizerEmail)]
    [TestCase("GDG", DemoDataSeeder.GdgOrganizerEmail)]
    [TestCase("ASCII", DemoDataSeeder.AsciiOrganizerEmail)]
    [TestCase("TPG", DemoDataSeeder.TpgOrganizerEmail)]
    [TestCase("IBITS", DemoDataSeeder.IbitsOrganizerEmail)]
    [TestCase("MCC", DemoDataSeeder.MccOrganizerEmail)]
    public async Task Every_event_hosting_organization_has_a_valid_linked_organizer_login(
        string shortCode,
        string email
    )
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var org = await db.Organizations.AsNoTracking().SingleAsync(o => o.ShortCode == shortCode);
            var user = await users.FindByEmailAsync(email);

            Assert.That(user, Is.Not.Null);
            Assert.That(user!.OrganizationId, Is.EqualTo(org.OrganizationId));
            Assert.That(await users.IsInRoleAsync(user, AppRoles.Organization), Is.True);
        }

        using var client = _factory.CreateNoRedirectClient();
        using var login = await client.LoginAsync(email, DemoDataSeeder.OrganizerPassword);
        Assert.That(login.IssuedAuthCookie(), Is.True);

        using var manage = await client.GetAsync("/Organizations/Manage");
        Assert.That(manage.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Seeded_events_span_this_week_with_today_check_in_and_tomorrow_morning_slots()
    {
        var nowUtc = DateTime.UtcNow;
        var nowLocal = PhilippineTime.ToLocal(nowUtc);
        var todayLocal = nowLocal.Date;

        List<Event> events;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            events = await db
                .Events.AsNoTracking()
                .Include(e => e.Organization)
                .Include(e => e.CreatedByUser)
                .OrderBy(e => e.EventId)
                .ToListAsync();
        }

        Assert.That(events.Count, Is.EqualTo(8));
        Assert.That(events.Count(e => e.Status == EventStatus.Approved), Is.EqualTo(7));
        Assert.That(events.Count(e => e.Status == EventStatus.PendingApproval), Is.EqualTo(1));

        foreach (var evt in events)
        {
            var startUtc = DateTime.SpecifyKind(evt.StartDateUtc, DateTimeKind.Utc);
            var endUtc = DateTime.SpecifyKind(evt.EndDateUtc, DateTimeKind.Utc);
            var deadlineUtc = DateTime.SpecifyKind(evt.RegistrationDeadlineUtc, DateTimeKind.Utc);

            Assert.That(endUtc, Is.GreaterThan(nowUtc), $"Event '{evt.Title}' should not have already ended.");
            Assert.That(endUtc, Is.LessThanOrEqualTo(nowUtc.AddDays(7)), $"Event '{evt.Title}' must be within 7 days.");
            Assert.That(startUtc, Is.LessThan(endUtc));
            // The two seeded today events keep registration open until they end; all others close by start.
            var isTodayEvent = evt.Title is "AWS Cloud Live Check-In Jam" or "GDG Evening Dev Mixer";
            Assert.That(deadlineUtc, Is.LessThanOrEqualTo(isTodayEvent ? endUtc : startUtc));
            Assert.That(evt.CreatedByUser.OrganizationId, Is.EqualTo(evt.OrganizationId));
        }

        var todayEvents = events
            .Where(e => e.Title is "AWS Cloud Live Check-In Jam" or "GDG Evening Dev Mixer")
            .ToList();
        Assert.That(todayEvents.Count, Is.EqualTo(2));
        Assert.That(todayEvents.Select(e => e.Organization.ShortCode), Is.EquivalentTo(new[] { "AWSCC", "GDG" }));
        foreach (var evt in todayEvents)
        {
            Assert.That(evt.Status, Is.EqualTo(EventStatus.Approved));
            Assert.That(DateTime.SpecifyKind(evt.EndDateUtc, DateTimeKind.Utc), Is.GreaterThan(nowUtc));
            Assert.That(evt.RegistrationDeadlineUtc, Is.EqualTo(evt.EndDateUtc));

            var checkTimeUtc = nowLocal.TimeOfDay >= TimeSpan.FromHours(15) ? nowUtc : evt.StartDateUtc;
            Assert.That(AttendanceWindow.IsOpen(evt.StartDateUtc, evt.EndDateUtc, checkTimeUtc), Is.True);
        }

        var tomorrowStartLocal = todayLocal.AddDays(1).AddHours(9);
        var tomorrowEndLocal = todayLocal.AddDays(1).AddHours(11);
        var tomorrowDeadlineLocal = todayLocal.AddDays(1).AddHours(8).AddMinutes(30);
        var tomorrowMorningEvents = events
            .Where(e =>
                e.Status == EventStatus.Approved
                && PhilippineTime.ToLocal(e.StartDateUtc) == tomorrowStartLocal
                && PhilippineTime.ToLocal(e.EndDateUtc) == tomorrowEndLocal
            )
            .ToList();

        Assert.That(tomorrowMorningEvents.Count, Is.EqualTo(2));
        Assert.That(
            tomorrowMorningEvents.Select(e => e.Organization.ShortCode),
            Is.EquivalentTo(new[] { "AWSCC", "GDG" })
        );
        Assert.That(
            tomorrowMorningEvents.All(e => PhilippineTime.ToLocal(e.RegistrationDeadlineUtc) == tomorrowDeadlineLocal),
            Is.True
        );
    }

    [Test]
    public async Task Seeded_registrations_have_unique_six_character_check_in_tokens()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var registrations = await db
            .Registrations.AsNoTracking()
            .Include(r => r.Event)
            .OrderBy(r => r.RegistrationId)
            .ToListAsync();

        Assert.That(registrations.Count, Is.EqualTo(4));
        Assert.That(
            registrations.Select(r => r.Event.Title),
            Is.EquivalentTo(
                new[]
                {
                    "AWS Cloud Live Check-In Jam",
                    "GDG Evening Dev Mixer",
                    "AWS Cloud Practitioner Study Jam",
                    DemoDataSeeder.FullEventTitle,
                }
            )
        );

        foreach (var registration in registrations)
        {
            Assert.That(CheckInTokenPattern().IsMatch(registration.CheckInToken), Is.True);
        }

        Assert.That(
            registrations.Select(r => r.CheckInToken).Distinct(StringComparer.Ordinal).Count(),
            Is.EqualTo(registrations.Count)
        );
    }

    [Test]
    public async Task Reseeding_redates_only_the_two_today_events_without_duplicating_or_touching_other_events()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        int initialRegistrationCount;
        string originalToken;
        int todayEventId;
        int decoyEventId;
        DateTime decoyStartUtc;
        DateTime decoyEndUtc;
        var weeklyStartUtc = new DateTime(2030, 1, 15, 1, 0, 0, DateTimeKind.Utc);
        var weeklyEndUtc = new DateTime(2030, 1, 15, 3, 0, 0, DateTimeKind.Utc);
        var weeklyDeadlineUtc = new DateTime(2030, 1, 14, 23, 30, 0, DateTimeKind.Utc);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stale = await db
                .Events.Where(e => e.Title == "AWS Cloud Live Check-In Jam" || e.Title == "GDG Evening Dev Mixer")
                .ToListAsync();
            Assert.That(stale.Count, Is.EqualTo(2));
            var staleOrgId = stale.Single(s => s.Title == "AWS Cloud Live Check-In Jam").OrganizationId;
            foreach (var evt in stale)
            {
                evt.StartDateUtc = DateTime.UtcNow.AddDays(-9);
                evt.EndDateUtc = DateTime.UtcNow.AddDays(-8);
                evt.RegistrationDeadlineUtc = DateTime.UtcNow.AddDays(-10);
            }

            var weekly = await db.Events.SingleAsync(e => e.Title == "Build with AI Workshop");
            weekly.StartDateUtc = weeklyStartUtc;
            weekly.EndDateUtc = weeklyEndUtc;
            weekly.RegistrationDeadlineUtc = weeklyDeadlineUtc;

            var gdgOrg = await db.Organizations.SingleAsync(o => o.ShortCode == "GDG");
            var gdgOrganizer = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.GdgOrganizerEmail);
            var decoy = new Event
            {
                OrganizationId = gdgOrg.OrganizationId,
                CreatedByUserId = gdgOrganizer.Id,
                Title = "AWS Cloud Live Check-In Jam",
                Description = "A separate event that merely shares the demo event title.",
                Category = EventCategory.Workshop,
                EventType = EventType.OnSite,
                StartDateUtc = new DateTime(2020, 1, 1, 1, 0, 0, DateTimeKind.Utc),
                EndDateUtc = new DateTime(2020, 1, 1, 3, 0, 0, DateTimeKind.Utc),
                RegistrationDeadlineUtc = new DateTime(2019, 12, 31, 23, 0, 0, DateTimeKind.Utc),
                Venue = "Separate Decoy Venue",
                Capacity = 10,
                Status = EventStatus.Approved,
            };
            db.Events.Add(decoy);
            await db.SaveChangesAsync();
            decoyEventId = decoy.EventId;
            decoyStartUtc = decoy.StartDateUtc;
            decoyEndUtc = decoy.EndDateUtc;
            initialRegistrationCount = await db.Registrations.CountAsync();
            originalToken = await db
                .Registrations.Where(r => r.Event.Title == "AWS Cloud Live Check-In Jam")
                .Select(r => r.CheckInToken)
                .SingleAsync();
            todayEventId = await db
                .Events.Where(e =>
                    e.Title == "AWS Cloud Live Check-In Jam"
                    && e.OrganizationId == staleOrgId
                    && e.EventId != decoyEventId
                )
                .Select(e => e.EventId)
                .SingleAsync();
        }

        var seedStartedUtc = DateTime.UtcNow;
        await DemoDataSeeder.SeedAsync(factory.Services);
        var seedFinishedUtc = DateTime.UtcNow;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.That(await db.Events.CountAsync(), Is.EqualTo(9));
            Assert.That(await db.Registrations.CountAsync(), Is.EqualTo(initialRegistrationCount));
            Assert.That(
                await db
                    .Registrations.Where(r => r.Event.Title == "AWS Cloud Live Check-In Jam")
                    .Select(r => r.CheckInToken)
                    .SingleAsync(),
                Is.EqualTo(originalToken)
            );
            var evt = await db.Events.AsNoTracking().SingleAsync(e => e.EventId == todayEventId);
            var startUtc = DateTime.SpecifyKind(evt.StartDateUtc, DateTimeKind.Utc);
            var endUtc = DateTime.SpecifyKind(evt.EndDateUtc, DateTimeKind.Utc);
            Assert.That(evt.RegistrationDeadlineUtc, Is.EqualTo(evt.EndDateUtc));
            Assert.That(endUtc - startUtc, Is.EqualTo(TimeSpan.FromHours(3)));

            // The showcase slot is today 17:00-20:00 PHT, or (after 19:30 PHT) a fallback starting 15 minutes after seeding.
            var seedStartedLocal = PhilippineTime.ToLocal(seedStartedUtc);
            var seedFinishedLocal = PhilippineTime.ToLocal(seedFinishedUtc);
            var startLocal = PhilippineTime.ToLocal(startUtc);
            var endLocal = PhilippineTime.ToLocal(endUtc);
            var isAfternoonSlot =
                startLocal.TimeOfDay == TimeSpan.FromHours(17)
                && endLocal.TimeOfDay == TimeSpan.FromHours(20)
                && startLocal.Date == endLocal.Date
                && (startLocal.Date == seedStartedLocal.Date || startLocal.Date == seedFinishedLocal.Date);
            var isFallbackSlot =
                startUtc >= seedStartedUtc.AddMinutes(15).AddSeconds(-1)
                && startUtc <= seedFinishedUtc.AddMinutes(15).AddSeconds(1);
            Assert.That(
                isAfternoonSlot || isFallbackSlot,
                Is.True,
                $"Reseeded today event should use the 17:00 PHT slot or the late fallback slot, got {startLocal:O}."
            );

            // The attendance window invariants never depend on the wall-clock time the test happens to run at.
            Assert.That(AttendanceWindow.IsOpen(startUtc, endUtc, startUtc), Is.True);
            Assert.That(AttendanceWindow.IsOpen(startUtc, endUtc, startUtc.AddHours(-2)), Is.True);
            Assert.That(AttendanceWindow.IsOpen(startUtc, endUtc, startUtc.AddHours(-2).AddSeconds(-1)), Is.False);
            Assert.That(AttendanceWindow.IsOpen(startUtc, endUtc, endUtc), Is.True);
            Assert.That(AttendanceWindow.IsOpen(startUtc, endUtc, endUtc.AddMinutes(5).AddTicks(-1)), Is.True);
            Assert.That(AttendanceWindow.IsOpen(startUtc, endUtc, endUtc.AddMinutes(5)), Is.False);
            if (isFallbackSlot)
            {
                Assert.That(AttendanceWindow.IsOpen(startUtc, endUtc, seedFinishedUtc), Is.True);
            }

            var decoy = await db.Events.AsNoTracking().SingleAsync(e => e.EventId == decoyEventId);
            Assert.That(decoy.StartDateUtc, Is.EqualTo(decoyStartUtc));
            Assert.That(decoy.EndDateUtc, Is.EqualTo(decoyEndUtc));

            var weekly = await db.Events.AsNoTracking().SingleAsync(e => e.Title == "Build with AI Workshop");
            Assert.That(weekly.StartDateUtc, Is.EqualTo(weeklyStartUtc));
            Assert.That(weekly.EndDateUtc, Is.EqualTo(weeklyEndUtc));
            Assert.That(weekly.RegistrationDeadlineUtc, Is.EqualTo(weeklyDeadlineUtc));
        }
    }

    [Test]
    public async Task Disabled_demo_seeding_leaves_database_empty()
    {
        using var unseeded = CCIScoveryWebApplicationFactory.CreateUnseeded();
        await using (var scope = unseeded.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.That(await db.Events.CountAsync(), Is.EqualTo(0));
            Assert.That(await db.Registrations.CountAsync(), Is.EqualTo(0));
        }

        var initializer = new DatabaseInitializer(
            unseeded.Services,
            Options.Create(new DatabaseOptions { SeedDemoData = false }),
            unseeded.Services.GetRequiredService<IHostEnvironment>(),
            NullLogger<DatabaseInitializer>.Instance
        );
        await initializer.StartAsync(CancellationToken.None);

        using (var scope = unseeded.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.That(await db.Events.CountAsync(), Is.EqualTo(0));
            Assert.That(await db.Registrations.CountAsync(), Is.EqualTo(0));
        }
    }

    [Test]
    public async Task Sample_events_seeder_schedules_weekly_showcase_without_demo_accounts()
    {
        using var unseeded = CCIScoveryWebApplicationFactory.CreateUnseeded();
        await DemoDataSeeder.EnsureBootstrapAdminAsync(
            unseeded.Services,
            "prod.showcase@example.test",
            "Strong@Pass123!",
            "Showcase Admin"
        );
        await DemoDataSeeder.EnsureSampleEventsAsync(unseeded.Services);

        var nowUtc = DateTime.UtcNow;
        var todayLocal = PhilippineTime.ToLocal(nowUtc).Date;

        using var scope = unseeded.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var events = await db.Events.AsNoTracking().Include(e => e.Organization).ToListAsync();

        Assert.That(events.Count, Is.EqualTo(8));
        Assert.That(events.Count(e => e.Status == EventStatus.Approved), Is.EqualTo(7));
        Assert.That(events.Count(e => e.Status == EventStatus.PendingApproval), Is.EqualTo(1));

        foreach (var evt in events)
        {
            Assert.That(
                DateTime.SpecifyKind(evt.EndDateUtc, DateTimeKind.Utc),
                Is.LessThanOrEqualTo(nowUtc.AddDays(7))
            );
            var isTodayEvent = evt.Title is "AWS Cloud Live Check-In Jam" or "GDG Evening Dev Mixer";
            Assert.That(
                evt.RegistrationDeadlineUtc,
                Is.LessThanOrEqualTo(isTodayEvent ? evt.EndDateUtc : evt.StartDateUtc)
            );
            if (isTodayEvent)
            {
                Assert.That(evt.RegistrationDeadlineUtc, Is.EqualTo(evt.EndDateUtc));
                Assert.That(
                    evt.RegistrationDeadlineUtc,
                    Is.GreaterThan(nowUtc),
                    "Today events stay open for registration until they end."
                );
            }
        }

        var tomorrowEvents = events
            .Where(e =>
                e.Status == EventStatus.Approved
                && PhilippineTime.ToLocal(e.StartDateUtc) == todayLocal.AddDays(1).AddHours(9)
                && PhilippineTime.ToLocal(e.EndDateUtc) == todayLocal.AddDays(1).AddHours(11)
            )
            .ToList();
        Assert.That(tomorrowEvents.Count, Is.EqualTo(2));

        foreach (
            var demoEmail in new[]
            {
                DemoDataSeeder.AdminEmail,
                DemoDataSeeder.OrganizerEmail,
                DemoDataSeeder.GdgOrganizerEmail,
                DemoDataSeeder.AsciiOrganizerEmail,
                DemoDataSeeder.TpgOrganizerEmail,
                DemoDataSeeder.IbitsOrganizerEmail,
                DemoDataSeeder.MccOrganizerEmail,
                DemoDataSeeder.StudentEmail,
            }
        )
        {
            Assert.That(await users.FindByEmailAsync(demoEmail), Is.Null);
        }
    }
}
