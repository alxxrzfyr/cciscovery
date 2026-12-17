using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed class EventDiscoveryTests : IDisposable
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
    private const string GoogleEvent = "Build with AI Workshop";
    private const string SeminarEvent = "Intro to Competitive Programming";
    private const string OnlineEvent = "Web Security Tech Talk";

    private async Task<string> GetBodyAsync(string url)
    {
        var response = await _factory.CreateNoRedirectClient().GetAsync(url);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return await response.Content.ReadAsStringAsync();
    }

    private async Task<int> EventIdAsync(string title)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Events.Where(e => e.Title == title).Select(e => e.EventId).SingleAsync();
    }

    [Test]
    public async Task Home_page_lists_approved_events_and_hides_pending_ones()
    {
        var body = await GetBodyAsync("/");

        Assert.That(body, Does.Contain(AwsEvent));
        Assert.That(body, Does.Contain(GoogleEvent));
        Assert.That(body, Does.Contain(OnlineEvent));
        Assert.That(body, Does.Not.Contain("Game Dev Night"));
    }

    [Test]
    public async Task Filtering_by_category_returns_only_matching_events()
    {
        var body = await GetBodyAsync("/Events?Category=Seminar");

        Assert.That(body, Does.Contain(SeminarEvent));
        Assert.That(body, Does.Not.Contain(AwsEvent));
        Assert.That(body, Does.Not.Contain(GoogleEvent));
    }

    [Test]
    public async Task Filtering_by_event_type_returns_only_matching_events()
    {
        var body = await GetBodyAsync("/Events?EventType=Online");

        Assert.That(body, Does.Contain(OnlineEvent));
        Assert.That(body, Does.Not.Contain(AwsEvent));
    }

    [Test]
    public async Task Filtering_by_organization_returns_only_that_organizations_events()
    {
        int gdgId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            gdgId = await db.Organizations.Where(o => o.ShortCode == "GDG").Select(o => o.OrganizationId).SingleAsync();
        }

        var body = await GetBodyAsync($"/Events?OrganizationId={gdgId}");

        Assert.That(body, Does.Contain(GoogleEvent));
        Assert.That(body, Does.Not.Contain(AwsEvent));
    }

    [Test]
    public async Task Search_matches_title_text_and_reports_when_nothing_matches()
    {
        var hit = await GetBodyAsync("/Events?Search=hackathon");
        Assert.That(hit, Does.Contain(DemoDataSeeder.FullEventTitle));
        Assert.That(hit, Does.Not.Contain(AwsEvent));

        var miss = await GetBodyAsync("/Events?Search=zzz-no-such-event");
        Assert.That(miss, Does.Contain("No events match these filters"));
    }

    [Test]
    public async Task Event_details_show_remaining_seats_from_confirmed_registrations()
    {
        var body = await GetBodyAsync($"/Events/Details/{await EventIdAsync(AwsEvent)}");

        Assert.That(body, Does.Contain(AwsEvent));
        Assert.That(body, Does.Contain("39 of 40 seats left"));
    }

    [Test]
    public async Task A_full_event_shows_full_and_registration_closed()
    {
        var body = await GetBodyAsync($"/Events/Details/{await EventIdAsync(DemoDataSeeder.FullEventTitle)}");

        Assert.That(body, Does.Contain(">Full<"));
        Assert.That(body, Does.Contain("Registration closed"));
    }

    [Test]
    public async Task Pending_and_unknown_events_return_404()
    {
        var client = _factory.CreateNoRedirectClient();
        var pendingId = await EventIdAsync(DemoDataSeeder.PendingEventTitle);

        Assert.That(
            (await client.GetAsync($"/Events/Details/{pendingId}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );
        Assert.That((await client.GetAsync("/Events/Details/999999")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Seeded_pending_event_really_is_pending_so_the_404_test_is_meaningful()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var status = await db
            .Events.Where(e => e.Title == DemoDataSeeder.PendingEventTitle)
            .Select(e => e.Status)
            .SingleAsync();

        Assert.That(status, Is.EqualTo(EventStatus.PendingApproval));
    }

    [Test]
    public async Task Extreme_date_filter_bounds_do_not_throw()
    {
        var body = await GetBodyAsync("/Events?DateFrom=0001-01-01&DateTo=9999-12-31");

        Assert.That(body, Does.Contain(AwsEvent));
    }

    [Test]
    public async Task Reversed_date_range_shows_validation_error_and_preserves_inputs_while_equal_dates_work()
    {
        var reversed = await GetBodyAsync("/Events?DateFrom=2026-12-22&DateTo=2026-12-20&EventType=Hybrid");

        Assert.That(reversed, Does.Contain("To date must be on or after the From date."));
        Assert.That(reversed, Does.Contain("value=\"2026-12-22\""));
        Assert.That(reversed, Does.Contain("value=\"2026-12-20\""));
        Assert.That(reversed, Does.Not.Contain("No events match these filters"));
        Assert.That(reversed, Does.Not.Contain("visually-hidden-focusable cci-sheet-search-go"));
        Assert.That(reversed, Does.Contain("class=\"cci-sheet-search-go\""));

        // Equal dates do not trigger a date range error.
        var equal = await GetBodyAsync("/Events?DateFrom=2026-12-21&DateTo=2026-12-21");
        Assert.That(equal, Does.Not.Contain("To date must be on or after the From date."));
    }
}
