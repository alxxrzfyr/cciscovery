using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Data;

/// <summary>
/// Ensures required RBAC roles always exist and optionally seeds idempotent local-development data
/// (sample organizations, demo accounts, and weekly sample events). Demo data is never enabled in Production.
/// </summary>
public static partial class DemoDataSeeder
{
    public const string AdminEmail = "admin@cciscovery.local";
    public const string AdminPassword = "Admin@123!";
    public const string OrganizerEmail = "org.awscc@cciscovery.local";
    public const string GdgOrganizerEmail = "org.gdg@cciscovery.local";
    public const string AsciiOrganizerEmail = "org.ascii@cciscovery.local";
    public const string TpgOrganizerEmail = "org.tpg@cciscovery.local";
    public const string IbitsOrganizerEmail = "org.ibits@cciscovery.local";
    public const string MccOrganizerEmail = "org.mcc@cciscovery.local";
    public const string OrganizerPassword = "OrgRep@123!";
    public const string StudentEmail = "student@cciscovery.local";
    public const string StudentPassword = "Student@123!";

    public const string PendingEventTitle = "MCC Game Dev Night (Pending Review)";
    public const string FullEventTitle = "Code for Campus Mini Hackathon";

    private const string ShowcaseMapUrl =
        "https://www.google.com/maps/search/?api=1&query=Polytechnic+University+of+the+Philippines+Sta.+Mesa";

    /// <summary>Idempotently ensures Student, Organization, and Administrator roles exist in every environment.</summary>
    public static async Task EnsureRolesAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var scope = services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>();

        foreach (var role in AppRoles.All)
        {
            if (!await roles.RoleExistsAsync(role))
            {
                Ensure(await roles.CreateAsync(new IdentityRole<int>(role)), "Role seeding failed");
            }
        }
    }

    /// <summary>Idempotently ensures the 8 canonical PUP CCIS student organizations exist without creating demo credentials.</summary>
    public static async Task EnsureOrganizationsAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var existingCodes = (
            await db.Organizations.AsNoTracking().Select(o => o.ShortCode).ToListAsync(cancellationToken)
        ).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var canonical = new[]
        {
            Org("AWSCC", "AWS Cloud Club", OrganizationStatus.Verified),
            Org("GDG", "Google Developer Group", OrganizationStatus.Verified),
            Org("ASCII", "ASCII", OrganizationStatus.Verified),
            Org("IBITS", "IBITS", OrganizationStatus.Verified),
            Org("TPG", "TPG", OrganizationStatus.Verified),
            Org("MCC", "MCC", OrganizationStatus.Verified),
            Org("JBECP", "JBECP", OrganizationStatus.Verified),
            Org("CNCP", "CNCP", OrganizationStatus.Pending),
        };

        var missing = canonical.Where(o => !existingCodes.Contains(o.ShortCode)).ToList();
        if (missing.Count > 0)
        {
            db.Organizations.AddRange(missing);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>Idempotently ensures an initial Administrator account exists from environment configuration.</summary>
    public static async Task EnsureBootstrapAdminAsync(
        IServiceProvider services,
        string email,
        string password,
        string? fullName,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        cancellationToken.ThrowIfCancellationRequested();

        await EnsureRolesAsync(services, cancellationToken);

        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var normalizedEmail = email.Trim();

        var existing = await users.FindByEmailAsync(normalizedEmail);
        if (existing is not null)
        {
            if (!await users.IsInRoleAsync(existing, AppRoles.Administrator))
            {
                var logger = scope.ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger(typeof(DemoDataSeeder));
                if (logger is not null)
                {
                    LogBootstrapAdminMissingRole(logger);
                }
            }
            return;
        }

        var user = new ApplicationUser
        {
            UserName = normalizedEmail,
            Email = normalizedEmail,
            EmailConfirmed = true,
            FullName = string.IsNullOrWhiteSpace(fullName) ? "CCIScovery Administrator" : fullName.Trim(),
        };

        Ensure(await users.CreateAsync(user, password), "Bootstrap admin seeding failed");

        var roleResult = await users.AddToRoleAsync(user, AppRoles.Administrator);
        if (!roleResult.Succeeded)
        {
            await users.DeleteAsync(user);
            Ensure(roleResult, "Bootstrap admin seeding failed");
        }
    }

    /// <summary>Idempotently seeds approved showcase events without creating demo accounts or passwords.</summary>
    public static async Task EnsureSampleEventsAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        await EnsureOrganizationsAsync(services, cancellationToken);

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var creator = (await users.GetUsersInRoleAsync(AppRoles.Administrator)).OrderBy(u => u.Id).FirstOrDefault();
        if (creator is null)
        {
            var logger = scope.ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger(typeof(DemoDataSeeder));
            if (logger is not null)
            {
                LogSampleEventsSkippedNoAdmin(logger);
            }
            return;
        }

        var byCode = await db.Organizations.ToDictionaryAsync(
            o => o.ShortCode,
            StringComparer.OrdinalIgnoreCase,
            cancellationToken
        );
        if (
            !byCode.ContainsKey("AWSCC")
            || !byCode.ContainsKey("GDG")
            || !byCode.ContainsKey("ASCII")
            || !byCode.ContainsKey("TPG")
            || !byCode.ContainsKey("IBITS")
            || !byCode.ContainsKey("MCC")
        )
        {
            return;
        }

        var nowUtc = DateTime.UtcNow;
        var todayLocal = PhilippineTime.ToLocal(nowUtc).Date;
        var existingEvents = await db.Events.ToListAsync(cancellationToken);
        var wasEmpty = existingEvents.Count == 0;

        foreach (var todayEvent in BuildTodayShowcaseEvents(nowUtc, todayLocal, byCode, _ => creator))
        {
            var current = existingEvents.FirstOrDefault(existing => MatchesDemoIdentity(existing, todayEvent));
            if (current is not null)
            {
                current.StartDateUtc = todayEvent.StartDateUtc;
                current.EndDateUtc = todayEvent.EndDateUtc;
                current.RegistrationDeadlineUtc = todayEvent.RegistrationDeadlineUtc;
            }
            else
            {
                db.Events.Add(todayEvent);
                existingEvents.Add(todayEvent);
            }
        }

        if (wasEmpty)
        {
            db.Events.AddRange(BuildWeeklyShowcaseEvents(todayLocal, byCode, _ => creator, fullEventCapacity: 50));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Idempotently seeds demo accounts, the weekly showcase events, and student registrations.
    /// When demo events already exist, their dates are re-anchored to the current Philippine week so
    /// today's on-site events always fall inside the attendance check-in window.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await EnsureRolesAsync(services, cancellationToken);
        await EnsureOrganizationsAsync(services, cancellationToken);

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var organizations = await db.Organizations.ToListAsync(cancellationToken);
        var byCode = organizations.ToDictionary(o => o.ShortCode, StringComparer.OrdinalIgnoreCase);

        await CreateUserAsync(users, AdminEmail, AdminPassword, "Demo Administrator", AppRoles.Administrator, null);

        var orgCreators = new Dictionary<string, ApplicationUser>(StringComparer.OrdinalIgnoreCase)
        {
            ["AWSCC"] = await CreateUserAsync(
                users,
                OrganizerEmail,
                OrganizerPassword,
                "Demo AWSCC Representative",
                AppRoles.Organization,
                byCode["AWSCC"].OrganizationId
            ),
            ["GDG"] = await CreateUserAsync(
                users,
                GdgOrganizerEmail,
                OrganizerPassword,
                "Demo GDG Representative",
                AppRoles.Organization,
                byCode["GDG"].OrganizationId
            ),
            ["ASCII"] = await CreateUserAsync(
                users,
                AsciiOrganizerEmail,
                OrganizerPassword,
                "Demo ASCII Representative",
                AppRoles.Organization,
                byCode["ASCII"].OrganizationId
            ),
            ["TPG"] = await CreateUserAsync(
                users,
                TpgOrganizerEmail,
                OrganizerPassword,
                "Demo TPG Representative",
                AppRoles.Organization,
                byCode["TPG"].OrganizationId
            ),
            ["IBITS"] = await CreateUserAsync(
                users,
                IbitsOrganizerEmail,
                OrganizerPassword,
                "Demo IBITS Representative",
                AppRoles.Organization,
                byCode["IBITS"].OrganizationId
            ),
            ["MCC"] = await CreateUserAsync(
                users,
                MccOrganizerEmail,
                OrganizerPassword,
                "Demo MCC Representative",
                AppRoles.Organization,
                byCode["MCC"].OrganizationId
            ),
        };

        var student = await CreateUserAsync(
            users,
            StudentEmail,
            StudentPassword,
            "Demo Student",
            AppRoles.Student,
            null
        );

        var nowUtc = DateTime.UtcNow;
        var todayLocal = PhilippineTime.ToLocal(nowUtc).Date;
        var todayDemoEvents = BuildTodayShowcaseEvents(nowUtc, todayLocal, byCode, code => orgCreators[code]);
        var weeklyShowcaseEvents = BuildWeeklyShowcaseEvents(
            todayLocal,
            byCode,
            code => orgCreators[code],
            fullEventCapacity: 1
        );

        var existingEvents = await db.Events.ToListAsync(cancellationToken);
        var existingByTitle = new Dictionary<string, Event>(StringComparer.Ordinal);
        foreach (var existing in existingEvents)
        {
            existingByTitle.TryAdd(existing.Title, existing);
        }

        // Only the two seeded "today" events are re-anchored on startup, matched by their exact seeded identity.
        foreach (var demoEvent in todayDemoEvents)
        {
            var current = existingEvents.FirstOrDefault(existing => MatchesDemoIdentity(existing, demoEvent));
            if (current is not null)
            {
                current.StartDateUtc = demoEvent.StartDateUtc;
                current.EndDateUtc = demoEvent.EndDateUtc;
                current.RegistrationDeadlineUtc = demoEvent.RegistrationDeadlineUtc;
                existingByTitle[demoEvent.Title] = current;
            }
            else
            {
                db.Events.Add(demoEvent);
                existingEvents.Add(demoEvent);
                existingByTitle[demoEvent.Title] = demoEvent;
            }
        }

        // Weekly showcase events are added only when the exact seeded event is missing; existing rows are never re-dated.
        foreach (var showcaseEvent in weeklyShowcaseEvents)
        {
            var current = existingEvents.FirstOrDefault(existing => MatchesDemoIdentity(existing, showcaseEvent))
                ?? showcaseEvent;
            if (current == showcaseEvent)
            {
                db.Events.Add(showcaseEvent);
                existingEvents.Add(showcaseEvent);
            }
            existingByTitle[showcaseEvent.Title] = current;
        }

        await db.SaveChangesAsync(cancellationToken);

        var usedTokens = (
            await db.Registrations.AsNoTracking().Select(r => r.CheckInToken).ToListAsync(cancellationToken)
        ).ToHashSet(StringComparer.Ordinal);
        var existingRegistrations = (
            await db
                .Registrations.AsNoTracking()
                .Select(r => new { r.UserId, r.EventId })
                .ToListAsync(cancellationToken)
        )
            .Select(r => (r.UserId, r.EventId))
            .ToHashSet();

        foreach (
            var title in new[]
            {
                "AWS Cloud Live Check-In Jam",
                "GDG Evening Dev Mixer",
                "AWS Cloud Practitioner Study Jam",
                FullEventTitle,
            }
        )
        {
            if (!existingByTitle.TryGetValue(title, out var evt))
            {
                continue;
            }

            if (!existingRegistrations.Add((student.Id, evt.EventId)))
            {
                continue;
            }

            db.Registrations.Add(Reg(student, evt, usedTokens));
            // The freshly added event (if it was missing) now has a real key after SaveChanges; keep tokens unique.
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static bool MatchesDemoIdentity(Event existing, Event template) =>
        string.Equals(existing.Title, template.Title, StringComparison.Ordinal)
        && existing.OrganizationId == template.OrganizationId
        && existing.CreatedByUserId == template.CreatedByUserId
        && existing.EventType == template.EventType
        && existing.Category == template.Category
        && string.Equals(existing.Venue, template.Venue, StringComparison.Ordinal);

    private static DateTime PhtToUtc(DateTime localPht) =>
        DateTime.SpecifyKind(localPht - PhilippineTime.Offset, DateTimeKind.Utc);

    private static Event[] BuildTodayShowcaseEvents(
        DateTime nowUtc,
        DateTime todayLocal,
        Dictionary<string, Organization> byCode,
        Func<string, ApplicationUser> creatorFor
    )
    {
        var todayStartUtc = PhtToUtc(todayLocal.AddHours(17));
        var todayEndUtc = PhtToUtc(todayLocal.AddHours(20));
        if (todayEndUtc <= nowUtc.AddMinutes(30))
        {
            todayStartUtc = nowUtc.AddMinutes(15);
            todayEndUtc = todayStartUtc.AddHours(3);
        }

        return
        [
            Evt(
                byCode["AWSCC"],
                creatorFor("AWSCC"),
                "AWS Cloud Live Check-In Jam",
                "Live hands-on AWS Cloud check-in session and interactive campus demo for CCIS students.",
                EventCategory.Workshop,
                EventType.OnSite,
                todayStartUtc,
                todayEndUtc,
                todayStartUtc,
                "PUP Main Campus, CCIS Computer Laboratory 2",
                ShowcaseMapUrl,
                40,
                EventStatus.Approved
            ),
            Evt(
                byCode["GDG"],
                creatorFor("GDG"),
                "GDG Evening Dev Mixer",
                "Evening developer mixer and lightning tech talks hosted by Google Developer Group PUP.",
                EventCategory.TechTalk,
                EventType.Hybrid,
                todayStartUtc,
                todayEndUtc,
                todayStartUtc,
                "CCIS Audio-Visual Room and Google Meet",
                ShowcaseMapUrl,
                50,
                EventStatus.Approved
            ),
        ];
    }

    private static Event[] BuildWeeklyShowcaseEvents(
        DateTime todayLocal,
        Dictionary<string, Organization> byCode,
        Func<string, ApplicationUser> creatorFor,
        int fullEventCapacity
    )
    {
        var tomorrowStartUtc = PhtToUtc(todayLocal.AddDays(1).AddHours(9));
        var tomorrowEndUtc = PhtToUtc(todayLocal.AddDays(1).AddHours(11));
        var tomorrowDeadlineUtc = PhtToUtc(todayLocal.AddDays(1).AddHours(8).AddMinutes(30));

        var day2StartUtc = PhtToUtc(todayLocal.AddDays(2).AddHours(13));
        var day2EndUtc = PhtToUtc(todayLocal.AddDays(2).AddHours(16));

        var day3StartUtc = PhtToUtc(todayLocal.AddDays(3).AddHours(13));
        var day3EndUtc = PhtToUtc(todayLocal.AddDays(3).AddHours(17));

        var day4StartUtc = PhtToUtc(todayLocal.AddDays(4).AddHours(18));
        var day4EndUtc = PhtToUtc(todayLocal.AddDays(4).AddHours(20));

        var day5StartUtc = PhtToUtc(todayLocal.AddDays(5).AddHours(17));
        var day5EndUtc = PhtToUtc(todayLocal.AddDays(5).AddHours(20));

        return
        [
            Evt(
                byCode["AWSCC"],
                creatorFor("AWSCC"),
                "AWS Cloud Practitioner Study Jam",
                "Hands-on review session for the AWS Cloud Practitioner exam, with practice questions and a guided console lab.",
                EventCategory.Workshop,
                EventType.OnSite,
                tomorrowStartUtc,
                tomorrowEndUtc,
                tomorrowDeadlineUtc,
                "PUP Main Campus, CCIS Computer Laboratory 1",
                ShowcaseMapUrl,
                40,
                EventStatus.Approved
            ),
            Evt(
                byCode["GDG"],
                creatorFor("GDG"),
                "Build with AI Workshop",
                "Learn to prototype a small assistant with Google's AI tooling. Bring a laptop and a Google account.",
                EventCategory.Workshop,
                EventType.Hybrid,
                tomorrowStartUtc,
                tomorrowEndUtc,
                tomorrowDeadlineUtc,
                "CCIS Audio-Visual Room and Google Meet",
                ShowcaseMapUrl,
                60,
                EventStatus.Approved
            ),
            Evt(
                byCode["ASCII"],
                creatorFor("ASCII"),
                "Intro to Competitive Programming",
                "A beginner seminar covering contest formats, common patterns and how to practice effectively.",
                EventCategory.Seminar,
                EventType.OnSite,
                day2StartUtc,
                day2EndUtc,
                day2StartUtc.AddHours(-1),
                "PUP Main Campus, CCIS Seminar Room",
                ShowcaseMapUrl,
                50,
                EventStatus.Approved
            ),
            Evt(
                byCode["TPG"],
                creatorFor("TPG"),
                FullEventTitle,
                "A short build-a-thon where teams ship a campus-themed web app in one afternoon.",
                EventCategory.Hackathon,
                EventType.OnSite,
                day3StartUtc,
                day3EndUtc,
                day3StartUtc.AddHours(-1),
                "PUP Main Campus, CCIS Innovation Hub",
                ShowcaseMapUrl,
                fullEventCapacity,
                EventStatus.Approved
            ),
            Evt(
                byCode["IBITS"],
                creatorFor("IBITS"),
                "Web Security Tech Talk",
                "An online talk on the most common web vulnerabilities and how students can avoid them.",
                EventCategory.TechTalk,
                EventType.Online,
                day4StartUtc,
                day4EndUtc,
                day4StartUtc.AddHours(-1),
                "Google Meet (link sent after registration)",
                null,
                100,
                EventStatus.Approved
            ),
            Evt(
                byCode["MCC"],
                creatorFor("MCC"),
                PendingEventTitle,
                "Submitted by the organization and waiting for administrator approval; it must not appear in discovery.",
                EventCategory.CommunityEvent,
                EventType.OnSite,
                day5StartUtc,
                day5EndUtc,
                day5StartUtc.AddHours(-1),
                "PUP Main Campus, CCIS Lounge",
                ShowcaseMapUrl,
                30,
                EventStatus.PendingApproval
            ),
        ];
    }

    private static Organization Org(string code, string name, OrganizationStatus status) =>
        new()
        {
            ShortCode = code,
            Name = name,
            Description = $"Official PUP CCIS student technology organization: {name}.",
            Status = status,
        };

    private static Event Evt(
        Organization org,
        ApplicationUser creator,
        string title,
        string description,
        EventCategory category,
        EventType type,
        DateTime startUtc,
        DateTime endUtc,
        DateTime registrationDeadlineUtc,
        string venue,
        string? mapUrl,
        int capacity,
        EventStatus status
    ) =>
        new()
        {
            OrganizationId = org.OrganizationId,
            CreatedByUserId = creator.Id,
            Title = title,
            Description = description,
            Category = category,
            EventType = type,
            StartDateUtc = startUtc,
            EndDateUtc = endUtc,
            RegistrationDeadlineUtc = registrationDeadlineUtc,
            Venue = venue,
            VenueMapUrl = type == EventType.Online ? null : mapUrl,
            Capacity = capacity,
            Status = status,
        };

    private static Registration Reg(ApplicationUser user, Event evt, HashSet<string> usedTokens)
    {
        string token;
        do
        {
            token = CheckInTokenGenerator.Generate();
        } while (!usedTokens.Add(token));

        return new Registration
        {
            UserId = user.Id,
            EventId = evt.EventId,
            Status = RegistrationStatus.Confirmed,
            CheckInToken = token,
        };
    }

    private static async Task<ApplicationUser> CreateUserAsync(
        UserManager<ApplicationUser> users,
        string email,
        string password,
        string fullName,
        string role,
        int? organizationId
    )
    {
        var existing = await users.FindByEmailAsync(email);
        if (existing is not null)
        {
            return existing;
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            OrganizationId = organizationId,
        };
        Ensure(await users.CreateAsync(user, password), "Demo seeding failed");
        Ensure(await users.AddToRoleAsync(user, role), "Demo seeding failed");
        return user;
    }

    private static void Ensure(IdentityResult result, string context)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"{context}: {string.Join("; ", result.Errors.Select(e => e.Description))}"
            );
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Bootstrap administrator account already exists without Administrator role; skipping role assignment."
    )]
    private static partial void LogBootstrapAdminMissingRole(ILogger logger);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "No Administrator account exists; skipping sample showcase event seeding."
    )]
    private static partial void LogSampleEventsSkippedNoAdmin(ILogger logger);
}
