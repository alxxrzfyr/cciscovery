using System.Globalization;
using System.Net;
using System.Text.Json;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class LiveUpdatesTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Admin_approval_immediately_bumps_student_and_organization_live_versions_and_pushes_over_sse()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();
        using var organizer = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var studentBefore = await GetVersionAsync(student);
        var orgBefore = await GetVersionAsync(organizer);

        Assert.True(studentBefore.Authenticated);
        Assert.Equal(AppRoles.Student, studentBefore.Role);
        Assert.True(orgBefore.Authenticated);
        Assert.Equal(AppRoles.Organization, orgBefore.Role);

        int pendingEventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var org = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
            var creator = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.OrganizerEmail);
            var now = DateTime.UtcNow;
            var evt = new Event
            {
                OrganizationId = org.OrganizationId,
                CreatedByUserId = creator.Id,
                Title = "Realtime Approval Push Event",
                Description = "Event used to verify realtime Admin approval sync.",
                Category = EventCategory.Workshop,
                EventType = EventType.OnSite,
                StartDateUtc = now.AddDays(4),
                EndDateUtc = now.AddDays(4).AddHours(2),
                RegistrationDeadlineUtc = now.AddDays(3),
                Venue = "CCIS Lab 1",
                Capacity = 50,
                Status = EventStatus.PendingApproval,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.Events.Add(evt);
            await db.SaveChangesAsync();
            pendingEventId = evt.EventId;
        }

        // Open a real SSE stream as Student before the Admin approves.
        using var sseCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var streamRequest = new HttpRequestMessage(HttpMethod.Get, "/live/stream");
        using var streamResponse = await student.SendAsync(
            streamRequest,
            HttpCompletionOption.ResponseHeadersRead,
            sseCts.Token
        );
        Assert.Equal(HttpStatusCode.OK, streamResponse.StatusCode);
        Assert.Equal("text/event-stream", streamResponse.Content.Headers.ContentType?.MediaType);

        await using var stream = await streamResponse.Content.ReadAsStreamAsync(sseCts.Token);
        using var reader = new StreamReader(stream);

        var initialFrame = await ReadNextDataFrameAsync(reader, sseCts.Token);
        Assert.Equal(studentBefore.Version, initialFrame.Version);

        // Admin approves the event while the Student SSE stream is open.
        var approveResponse = await admin.PostFormAsync(
            $"/Admin/Events/Approve/{pendingEventId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Events/Pending"
        );
        Assert.Equal(HttpStatusCode.Redirect, approveResponse.StatusCode);

        // Student SSE stream receives the live push immediately without polling.
        var pushedFrame = await ReadNextDataFrameAsync(reader, sseCts.Token);
        Assert.True(pushedFrame.Version > initialFrame.Version);

        // Organization live version also bumped immediately, and public discovery already shows the event.
        var orgAfter = await GetVersionAsync(organizer);
        Assert.True(orgAfter.Version > orgBefore.Version);

        var discoveryHtml = await student.GetStringAsync("/Events", sseCts.Token);
        Assert.Contains("Realtime Approval Push Event", discoveryHtml, StringComparison.Ordinal);

        await sseCts.CancelAsync();
    }

    [Fact]
    public async Task Admin_role_change_immediately_marks_target_user_unauthenticated_in_live_snapshot()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        int studentId;
        int orgId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            studentId = await db
                .Users.Where(u => u.Email == DemoDataSeeder.StudentEmail)
                .Select(u => u.Id)
                .SingleAsync();
            orgId = await db
                .Organizations.Where(o => o.ShortCode == "AWSCC")
                .Select(o => o.OrganizationId)
                .SingleAsync();
        }

        var before = await GetVersionAsync(student);
        Assert.True(before.Authenticated);

        var setRoleResponse = await admin.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = studentId.ToString(CultureInfo.InvariantCulture),
                ["role"] = AppRoles.Organization,
                ["organizationId"] = orgId.ToString(CultureInfo.InvariantCulture),
            },
            tokenFromPage: "/Admin/Users"
        );
        Assert.Equal(HttpStatusCode.Redirect, setRoleResponse.StatusCode);

        // Student's live snapshot immediately reports authenticated=false so client reloads to login.
        var after = await GetVersionAsync(student);
        Assert.False(after.Authenticated);
        Assert.Equal(string.Empty, after.Role);
    }

    private static async Task<LiveSnapshotPayload> GetVersionAsync(HttpClient client)
    {
        var response = await client.GetAsync("/live/version");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<LiveSnapshotPayload>(json, JsonOptions)!;
    }

    private static async Task<LiveSnapshotPayload> ReadNextDataFrameAsync(
        StreamReader reader,
        CancellationToken cancellationToken
    )
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                throw new EndOfStreamException("SSE stream closed before receiving a data frame.");
            }

            if (line.StartsWith("data: ", StringComparison.Ordinal))
            {
                var json = line["data: ".Length..];
                return JsonSerializer.Deserialize<LiveSnapshotPayload>(json, JsonOptions)!;
            }
        }
    }

    private sealed record LiveSnapshotPayload(long Version, bool Authenticated, string Role);
}
