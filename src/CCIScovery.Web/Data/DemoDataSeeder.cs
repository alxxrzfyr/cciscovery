using System.Security.Cryptography;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Data;

/// <summary>
/// Ensures required RBAC roles always exist and optionally seeds idempotent local-development data
/// (sample organizations, three demo accounts, and sample events). Demo data is never enabled in Production.
/// </summary>
public static partial class DemoDataSeeder
{
    public const string AdminEmail = "admin@cciscovery.local";
    public const string AdminPassword = "Admin@123!";
    public const string OrganizerEmail = "org.awscc@cciscovery.local";
    public const string OrganizerPassword = "OrgRep@123!";
    public const string StudentEmail = "student@cciscovery.local";
    public const string StudentPassword = "Student@123!";

    public const string PendingEventTitle = "MCC Game Dev Night (Pending Review)";
    public const string FullEventTitle = "Code for Campus Mini Hackathon";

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
        if (await db.Events.AnyAsync(cancellationToken))
        {
            return;
        }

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
            !byCode.TryGetValue("AWSCC", out var awscc)
            || !byCode.TryGetValue("GDG", out var gdg)
            || !byCode.TryGetValue("ASCII", out var ascii)
            || !byCode.TryGetValue("TPG", out var tpg)
            || !byCode.TryGetValue("IBITS", out var ibits)
            || !byCode.TryGetValue("MCC", out var mcc)
        )
        {
            return;
        }

        var now = DateTime.UtcNow;
        const string map =
            "https://www.google.com/maps/search/?api=1&query=Polytechnic+University+of+the+Philippines+Sta.+Mesa";

        db.Events.AddRange(
            Evt(
                awscc,
                creator,
                "AWS Cloud Practitioner Study Jam",
                "Hands-on review session for the AWS Cloud Practitioner exam, with practice questions and a guided console lab.",
                EventCategory.Workshop,
                EventType.OnSite,
                now.AddDays(5),
                "PUP Main Campus, CCIS Computer Laboratory 1",
                map,
                40,
                EventStatus.Approved
            ),
            Evt(
                gdg,
                creator,
                "Build with AI Workshop",
                "Learn to prototype a small assistant with Google's AI tooling. Bring a laptop and a Google account.",
                EventCategory.Workshop,
                EventType.Hybrid,
                now.AddDays(9),
                "CCIS Audio-Visual Room and Google Meet",
                map,
                60,
                EventStatus.Approved
            ),
            Evt(
                ascii,
                creator,
                "Intro to Competitive Programming",
                "A beginner seminar covering contest formats, common patterns and how to practice effectively.",
                EventCategory.Seminar,
                EventType.OnSite,
                now.AddDays(12),
                "PUP Main Campus, CCIS Seminar Room",
                map,
                50,
                EventStatus.Approved
            ),
            Evt(
                tpg,
                creator,
                FullEventTitle,
                "A short build-a-thon where teams ship a campus-themed web app in one afternoon.",
                EventCategory.Hackathon,
                EventType.OnSite,
                now.AddDays(14),
                "PUP Main Campus, CCIS Innovation Hub",
                map,
                50,
                EventStatus.Approved
            ),
            Evt(
                ibits,
                creator,
                "Web Security Tech Talk",
                "An online talk on the most common web vulnerabilities and how students can avoid them.",
                EventCategory.TechTalk,
                EventType.Online,
                now.AddDays(20),
                "Google Meet (link sent after registration)",
                null,
                100,
                EventStatus.Approved
            ),
            Evt(
                mcc,
                creator,
                PendingEventTitle,
                "Submitted by the organization and waiting for administrator approval; it must not appear in discovery.",
                EventCategory.CommunityEvent,
                EventType.OnSite,
                now.AddDays(25),
                "PUP Main Campus, CCIS Lounge",
                map,
                30,
                EventStatus.PendingApproval
            )
        );
        await db.SaveChangesAsync(cancellationToken);
    }

    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await EnsureRolesAsync(services, cancellationToken);
        await EnsureOrganizationsAsync(services, cancellationToken);

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (await db.Events.AnyAsync(cancellationToken))
        {
            return;
        }

        var organizations = await db.Organizations.ToListAsync(cancellationToken);
        var byCode = organizations.ToDictionary(o => o.ShortCode, StringComparer.OrdinalIgnoreCase);

        var admin = await CreateUserAsync(
            users,
            AdminEmail,
            AdminPassword,
            "Demo Administrator",
            AppRoles.Administrator,
            null
        );
        var organizer = await CreateUserAsync(
            users,
            OrganizerEmail,
            OrganizerPassword,
            "Demo AWSCC Representative",
            AppRoles.Organization,
            byCode["AWSCC"].OrganizationId
        );
        var student = await CreateUserAsync(
            users,
            StudentEmail,
            StudentPassword,
            "Demo Student",
            AppRoles.Student,
            null
        );

        var now = DateTime.UtcNow;
        const string map =
            "https://www.google.com/maps/search/?api=1&query=Polytechnic+University+of+the+Philippines+Sta.+Mesa";

        var events = new[]
        {
            Evt(
                byCode["AWSCC"],
                organizer,
                "AWS Cloud Practitioner Study Jam",
                "Hands-on review session for the AWS Cloud Practitioner exam, with practice questions and a guided console lab.",
                EventCategory.Workshop,
                EventType.OnSite,
                now.AddDays(5),
                "PUP Main Campus, CCIS Computer Laboratory 1",
                map,
                40,
                EventStatus.Approved
            ),
            Evt(
                byCode["GDG"],
                admin,
                "Build with AI Workshop",
                "Learn to prototype a small assistant with Google's AI tooling. Bring a laptop and a Google account.",
                EventCategory.Workshop,
                EventType.Hybrid,
                now.AddDays(9),
                "CCIS Audio-Visual Room and Google Meet",
                map,
                60,
                EventStatus.Approved
            ),
            Evt(
                byCode["ASCII"],
                admin,
                "Intro to Competitive Programming",
                "A beginner seminar covering contest formats, common patterns and how to practice effectively.",
                EventCategory.Seminar,
                EventType.OnSite,
                now.AddDays(12),
                "PUP Main Campus, CCIS Seminar Room",
                map,
                50,
                EventStatus.Approved
            ),
            Evt(
                byCode["TPG"],
                admin,
                FullEventTitle,
                "A short build-a-thon where teams ship a campus-themed web app in one afternoon.",
                EventCategory.Hackathon,
                EventType.OnSite,
                now.AddDays(14),
                "PUP Main Campus, CCIS Innovation Hub",
                map,
                1,
                EventStatus.Approved
            ),
            Evt(
                byCode["IBITS"],
                admin,
                "Web Security Tech Talk",
                "An online talk on the most common web vulnerabilities and how students can avoid them.",
                EventCategory.TechTalk,
                EventType.Online,
                now.AddDays(20),
                "Google Meet (link sent after registration)",
                null,
                100,
                EventStatus.Approved
            ),
            Evt(
                byCode["MCC"],
                admin,
                PendingEventTitle,
                "Submitted by the organization and waiting for administrator approval; it must not appear in discovery.",
                EventCategory.CommunityEvent,
                EventType.OnSite,
                now.AddDays(25),
                "PUP Main Campus, CCIS Lounge",
                map,
                30,
                EventStatus.PendingApproval
            ),
        };
        db.Events.AddRange(events);
        await db.SaveChangesAsync(cancellationToken);

        db.Registrations.AddRange(
            Reg(student, events.Single(e => e.Title == "AWS Cloud Practitioner Study Jam")),
            Reg(student, events.Single(e => e.Title == FullEventTitle))
        );
        await db.SaveChangesAsync(cancellationToken);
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
            EndDateUtc = startUtc.AddHours(3),
            RegistrationDeadlineUtc = startUtc.AddDays(-1),
            Venue = venue,
            VenueMapUrl = type == EventType.Online ? null : mapUrl,
            Capacity = capacity,
            Status = status,
        };

    private static Registration Reg(ApplicationUser user, Event evt) =>
        new()
        {
            UserId = user.Id,
            EventId = evt.EventId,
            Status = RegistrationStatus.Confirmed,
            CheckInToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)),
        };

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
