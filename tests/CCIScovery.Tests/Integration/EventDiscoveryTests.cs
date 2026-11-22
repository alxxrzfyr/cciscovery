using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Domain.Enums;
using CCIScovery.Web.Infrastructure.Data;
using CCIScovery.Web.Infrastructure.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class EventDiscoveryTests(CCIScoveryWebApplicationFactory factory)
    : IClassFixture<CCIScoveryWebApplicationFactory>
{
    private const string AwsEvent = "AWS Cloud Practitioner Study Jam";
    private const string GoogleEvent = "Build with AI Workshop";
    private const string SeminarEvent = "Intro to Competitive Programming";
    private const string OnlineEvent = "Web Security Tech Talk";

    private async Task<string> GetBodyAsync(string url)
    {
        var response = await factory.CreateNoRedirectClient().GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private async Task<int> EventIdAsync(string title)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Events.Where(e => e.Title == title).Select(e => e.EventId).SingleAsync();
    }

    [Fact]
    public async Task Home_page_lists_approved_events_and_hides_pending_ones()
    {
        var body = await GetBodyAsync("/");

        Assert.Contains(AwsEvent, body);
        Assert.Contains(GoogleEvent, body);
        Assert.Contains(OnlineEvent, body);
        Assert.DoesNotContain("Game Dev Night", body);
    }

    [Fact]
    public async Task Filtering_by_category_returns_only_matching_events()
    {
        var body = await GetBodyAsync("/Events?Category=Seminar");

        Assert.Contains(SeminarEvent, body);
        Assert.DoesNotContain(AwsEvent, body);
        Assert.DoesNotContain(GoogleEvent, body);
    }

    [Fact]
    public async Task Filtering_by_event_type_returns_only_matching_events()
    {
        var body = await GetBodyAsync("/Events?EventType=Online");

        Assert.Contains(OnlineEvent, body);
        Assert.DoesNotContain(AwsEvent, body);
    }

    [Fact]
    public async Task Filtering_by_organization_returns_only_that_organizations_events()
    {
        int gdgId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            gdgId = await db.Organizations.Where(o => o.ShortCode == "GDG").Select(o => o.OrganizationId).SingleAsync();
        }

        var body = await GetBodyAsync($"/Events?OrganizationId={gdgId}");

        Assert.Contains(GoogleEvent, body);
        Assert.DoesNotContain(AwsEvent, body);
    }

    [Fact]
    public async Task Search_matches_title_text_and_reports_when_nothing_matches()
    {
        var hit = await GetBodyAsync("/Events?Search=hackathon");
        Assert.Contains(DemoDataSeeder.FullEventTitle, hit);
        Assert.DoesNotContain(AwsEvent, hit);

        var miss = await GetBodyAsync("/Events?Search=zzz-no-such-event");
        Assert.Contains("No events match these filters", miss);
    }

    [Fact]
    public async Task Event_details_show_remaining_seats_from_confirmed_registrations()
    {
        var body = await GetBodyAsync($"/Events/Details/{await EventIdAsync(AwsEvent)}");

        Assert.Contains(AwsEvent, body);
        Assert.Contains("39 of 40 seats left", body);
    }

    [Fact]
    public async Task A_full_event_shows_full_and_registration_closed()
    {
        var body = await GetBodyAsync($"/Events/Details/{await EventIdAsync(DemoDataSeeder.FullEventTitle)}");

        Assert.Contains(">Full<", body);
        Assert.Contains("Registration closed", body);
    }

    [Fact]
    public async Task Pending_and_unknown_events_return_404()
    {
        var client = factory.CreateNoRedirectClient();
        var pendingId = await EventIdAsync(DemoDataSeeder.PendingEventTitle);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Events/Details/{pendingId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Events/Details/999999")).StatusCode);
    }

    [Fact]
    public async Task Seeded_pending_event_really_is_pending_so_the_404_test_is_meaningful()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var status = await db
            .Events.Where(e => e.Title == DemoDataSeeder.PendingEventTitle)
            .Select(e => e.Status)
            .SingleAsync();

        Assert.Equal(EventStatus.PendingApproval, status);
    }

    [Fact]
    public async Task Extreme_date_filter_bounds_do_not_throw()
    {
        var body = await GetBodyAsync("/Events?DateFrom=0001-01-01&DateTo=9999-12-31");

        Assert.Contains(AwsEvent, body);
    }
}
