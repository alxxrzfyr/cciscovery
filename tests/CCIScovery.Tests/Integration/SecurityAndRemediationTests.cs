using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed class SecurityAndRemediationTests
{
    [TestCase("/Admin")]
    [TestCase("/Admin/Events/Pending")]
    [TestCase("/Admin/Events/Approved")]
    [TestCase("/Admin/Events/Details/1")]
    [TestCase("/Admin/Organizations")]
    [TestCase("/Admin/Users")]
    [TestCase("/Organizations/Manage")]
    [TestCase("/Organizations/Events/Create")]
    [TestCase("/Organizations/Events/Edit/1")]
    [TestCase("/Organizations/Events/Participants/1")]
    [TestCase("/Organizations/Profile")]
    [TestCase("/Organizations/Logo")]
    [TestCase("/Profile")]
    [TestCase("/Profile/Photo")]
    [TestCase("/Profile/Logos/1")]
    [TestCase("/Registrations/Mine")]
    [TestCase("/Bookmarks/Mine")]
    [TestCase("/Schedule")]
    [TestCase("/Attendance/Ticket/1")]
    [TestCase("/Attendance/Scan/1")]
    public async Task Anonymous_requests_to_protected_routes_redirect_to_login(string path)
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        using var response = await client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));
    }

    [Test]
    public async Task Authorization_matrix_enforces_role_boundaries()
    {
        using var factory = new CCIScoveryWebApplicationFactory();

        int approvedEventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            approvedEventId = await db
                .Events.Where(e => e.Status == EventStatus.Approved)
                .Select(e => e.EventId)
                .FirstAsync();
        }

        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        Assert.That((await student.GetAsync("/Events")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(
            (await student.GetAsync($"/Events/Details/{approvedEventId}")).StatusCode,
            Is.EqualTo(HttpStatusCode.OK)
        );
        Assert.That((await student.GetAsync("/Profile")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await student.GetAsync("/Profile/Photo")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        foreach (
            var path in new[]
            {
                "/Admin",
                "/Admin/Events/Details/1",
                "/Admin/Users",
                "/Organizations/Manage",
                "/Organizations/Profile",
                "/Organizations/Logo",
                $"/Attendance/Scan/{approvedEventId}",
            }
        )
        {
            using var resp = await student.GetAsync(path);
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(resp.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
        }

        using var org = factory.CreateNoRedirectClient();
        await org.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        foreach (
            var path in new[]
            {
                "/Admin",
                "/Admin/Users",
                "/Events",
                $"/Events/Details/{approvedEventId}",
                "/Registrations/Mine",
                "/Bookmarks/Mine",
                "/Schedule",
                "/Profile",
                "/Profile/Photo",
                "/Profile/Logos/1",
            }
        )
        {
            using var resp = await org.GetAsync(path);
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(resp.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
        }

        var orgManageHtml = await org.GetStringAsync("/Organizations/Manage");
        Assert.That(orgManageHtml, Does.Not.Contain("Browse events"));

        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        foreach (
            var path in new[]
            {
                "/Events",
                $"/Events/Details/{approvedEventId}",
                "/Organizations/Manage",
                "/Organizations/Profile",
                "/Organizations/Logo",
                "/Organizations/Events/Create",
                $"/Attendance/Scan/{approvedEventId}",
                "/Registrations/Mine",
                "/Bookmarks/Mine",
                "/Schedule",
                "/Profile",
                "/Profile/Photo",
                "/Profile/Logos/1",
            }
        )
        {
            using var resp = await admin.GetAsync(path);
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(resp.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
        }

        var adminDashboardHtml = await admin.GetStringAsync("/Admin");
        Assert.That(adminDashboardHtml, Does.Not.Contain("Browse events"));
        Assert.That(adminDashboardHtml, Does.Not.Contain("Organizer workspace"));
    }

    [Test]
    public async Task Demoted_administrator_loses_access_on_very_next_request()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        int secondAdminId;
        const string secondAdminEmail = "second.admin@example.test";
        const string secondAdminPass = "SecondAdmin@123!";

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = secondAdminEmail,
                Email = secondAdminEmail,
                EmailConfirmed = true,
                FullName = "Second Admin",
            };
            Assert.That((await users.CreateAsync(user, secondAdminPass)).Succeeded, Is.True);
            Assert.That((await users.AddToRoleAsync(user, AppRoles.Administrator)).Succeeded, Is.True);
            secondAdminId = user.Id;
        }

        using var secondAdminClient = factory.CreateNoRedirectClient();
        await secondAdminClient.LoginAsync(secondAdminEmail, secondAdminPass);
        using var beforeDemotion = await secondAdminClient.GetAsync("/Admin");
        Assert.That(beforeDemotion.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var primaryAdmin = factory.CreateNoRedirectClient();
        await primaryAdmin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var demote = await primaryAdmin.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = secondAdminId.ToString(CultureInfo.InvariantCulture),
                ["role"] = AppRoles.Student,
            },
            tokenFromPage: "/Admin/Users"
        );
        Assert.That(demote.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        // Existing cookie must be rejected immediately on the very next request.
        using var afterDemotion = await secondAdminClient.GetAsync("/Admin");
        Assert.That(afterDemotion.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(afterDemotion.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));
    }

    [Test]
    public async Task Login_rate_limiter_returns_429_with_designed_view_and_preserves_campus_nat_peers()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        var token = await client.GetAntiforgeryTokenAsync("/Auth/Login");

        HttpResponseMessage? throttled = null;
        for (var i = 0; i < 12; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "/Auth/Login")
            {
                Content = new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["Email"] = "burst.target@example.test",
                        ["Password"] = "Wrong@Pass1!",
                        ["__RequestVerificationToken"] = token,
                    }
                ),
            };
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
            var resp = await client.SendAsync(req);
            if (resp.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throttled = resp;
                break;
            }
            resp.Dispose();
        }

        Assert.That(throttled, Is.Not.Null);
        Assert.That(throttled.Headers.Contains("Retry-After"), Is.True);
        var html = await throttled.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Please wait a moment"));
        Assert.That(html, Does.Contain("cci-rate-limit-pass"));
        throttled.Dispose();

        // Non-HTML request gets plain text 429 without HTML wrapper.
        using var apiReq = new HttpRequestMessage(HttpMethod.Post, "/Auth/Login")
        {
            Content = new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["Email"] = "burst.target@example.test",
                    ["Password"] = "Wrong@Pass1!",
                    ["__RequestVerificationToken"] = token,
                }
            ),
        };
        apiReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var apiResp = await client.SendAsync(apiReq);
        Assert.That(apiResp.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(apiResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/plain"));

        // Campus NAT peer on the same IP logging in with a different email is NOT blocked.
        using var peer = factory.CreateNoRedirectClient();
        using var peerResp = await peer.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        Assert.That(peerResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
    }

    [Test]
    public async Task Login_returns_identical_generic_error_for_unknown_and_locked_out_accounts()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        var token = await client.GetAntiforgeryTokenAsync("/Auth/Login");

        string? lockedBody = null;
        for (var i = 0; i < 6; i++)
        {
            using var resp = await client.PostAsync(
                "/Auth/Login",
                new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["Email"] = DemoDataSeeder.StudentEmail,
                        ["Password"] = "Wrong@Pass1!",
                        ["__RequestVerificationToken"] = token,
                    }
                )
            );
            lockedBody = await resp.Content.ReadAsStringAsync();
        }

        using var unknownResp = await client.PostAsync(
            "/Auth/Login",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["Email"] = "definitely.missing@example.test",
                    ["Password"] = "Wrong@Pass1!",
                    ["__RequestVerificationToken"] = token,
                }
            )
        );
        var unknownBody = await unknownResp.Content.ReadAsStringAsync();

        Assert.That(lockedBody, Does.Contain("Invalid email or password."));
        Assert.That(unknownBody, Does.Contain("Invalid email or password."));
        Assert.That(lockedBody, Does.Not.Contain("locked").IgnoreCase);
    }

    [Test]
    public async Task Authenticated_responses_set_no_store_on_dynamic_pages_only_and_not_on_static_assets()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        using var dynamicResp = await client.GetAsync("/Admin/Users");
        Assert.That(dynamicResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dynCc = dynamicResp.Headers.CacheControl?.ToString() ?? string.Empty;
        Assert.That(dynCc, Does.Contain("no-store").IgnoreCase);

        foreach (
            var staticPath in new[]
            {
                "/css/site.css",
                "/js/site.js",
                "/img/pup-campus.webp",
                "/fonts/satoshi-variable.woff2",
            }
        )
        {
            using var staticResp = await client.GetAsync(staticPath);
            Assert.That(staticResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var staticCc = staticResp.Headers.CacheControl?.ToString() ?? string.Empty;
            Assert.That(staticCc, Does.Not.Contain("no-store").IgnoreCase);
            Assert.That(staticCc, Does.Contain("public").IgnoreCase);
        }
    }

    [Test]
    public async Task Authenticated_users_are_bounced_from_login_and_register_and_register_preserves_local_return_url()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        using var loginGet = await student.GetAsync("/Auth/Login");
        Assert.That(loginGet.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(loginGet.Headers.Location!.OriginalString, Is.EqualTo("/Events"));

        using var registerGet = await student.GetAsync("/Auth/Register");
        Assert.That(registerGet.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(registerGet.Headers.Location!.OriginalString, Is.EqualTo("/Events"));

        // Fresh user registering with local returnUrl is redirected there; external URL is rejected.
        using var anon = factory.CreateNoRedirectClient();
        using var localReg = await anon.PostFormAsync(
            "/Auth/Register?returnUrl=%2FSchedule",
            new Dictionary<string, string>
            {
                ["FullName"] = "Return Student",
                ["Email"] = "return.student@example.test",
                ["Password"] = "Valid@Pass1",
                ["ConfirmPassword"] = "Valid@Pass1",
                ["AcceptTerms"] = "true",
                ["ReturnUrl"] = "/Schedule",
            },
            tokenFromPage: "/Auth/Register?returnUrl=%2FSchedule"
        );
        Assert.That(localReg.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(localReg.Headers.Location!.OriginalString, Is.EqualTo("/Schedule"));

        using var anon2 = factory.CreateNoRedirectClient();
        using var openRedirectReg = await anon2.PostFormAsync(
            "/Auth/Register",
            new Dictionary<string, string>
            {
                ["FullName"] = "Safe Student",
                ["Email"] = "safe.student@example.test",
                ["Password"] = "Valid@Pass1",
                ["ConfirmPassword"] = "Valid@Pass1",
                ["AcceptTerms"] = "true",
                ["ReturnUrl"] = "https://evil.example/phish",
            },
            tokenFromPage: "/Auth/Register"
        );
        Assert.That(openRedirectReg.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(openRedirectReg.Headers.Location!.OriginalString, Does.Not.Contain("evil.example"));
    }

    [Test]
    public async Task Registration_cancel_is_blocked_after_present_or_event_end()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        int checkedInRegId;
        int endedEventRegId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var studentUser = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.StudentEmail);
            var organizer = await db
                .Users.Where(u => u.Email == DemoDataSeeder.OrganizerEmail)
                .Select(u => new { u.Id, u.OrganizationId })
                .SingleAsync();

            var reg = await db.Registrations.Include(r => r.Event).FirstAsync(r => r.UserId == studentUser.Id);
            reg.AttendanceStatus = AttendanceStatus.Present;
            reg.CheckedInAtUtc = DateTime.UtcNow;

            var endedEvent = new Event
            {
                OrganizationId = organizer.OrganizationId!.Value,
                CreatedByUserId = organizer.Id,
                Title = "Ended Cancel Guard Event",
                Description = "Already-ended event whose pending registration must not be cancellable.",
                Category = EventCategory.Workshop,
                EventType = EventType.OnSite,
                StartDateUtc = DateTime.UtcNow.AddDays(-2),
                EndDateUtc = DateTime.UtcNow.AddHours(-1),
                RegistrationDeadlineUtc = DateTime.UtcNow.AddDays(-3),
                Venue = "Lab 3",
                Capacity = 30,
                Status = EventStatus.Approved,
            };
            db.Events.Add(endedEvent);
            await db.SaveChangesAsync();

            var endedReg = new Registration
            {
                EventId = endedEvent.EventId,
                UserId = studentUser.Id,
                Status = RegistrationStatus.Confirmed,
                AttendanceStatus = AttendanceStatus.Pending,
                CheckInToken = "FEDCBA9876543210FEDCBA9876543210",
                RegisteredAtUtc = DateTime.UtcNow.AddDays(-4),
            };
            db.Registrations.Add(endedReg);
            await db.SaveChangesAsync();

            checkedInRegId = reg.RegistrationId;
            endedEventRegId = endedReg.RegistrationId;
        }

        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        using var cancelResp = await student.PostFormAsync(
            $"/Registrations/Cancel/{checkedInRegId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Events"
        );
        Assert.That(cancelResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(
            await student.GetStringAsync("/Registrations/Mine"),
            Does.Contain("Checked-in registrations cannot be cancelled.")
        );

        using var endedCancelResp = await student.PostFormAsync(
            $"/Registrations/Cancel/{endedEventRegId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Events"
        );
        Assert.That(endedCancelResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(
            await student.GetStringAsync("/Registrations/Mine"),
            Does.Contain("Registrations cannot be cancelled after the event has ended.")
        );

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var checkedInReg = await db
                .Registrations.AsNoTracking()
                .SingleAsync(r => r.RegistrationId == checkedInRegId);
            var endedReg = await db.Registrations.AsNoTracking().SingleAsync(r => r.RegistrationId == endedEventRegId);
            Assert.That(checkedInReg.Status, Is.EqualTo(RegistrationStatus.Confirmed));
            Assert.That(endedReg.Status, Is.EqualTo(RegistrationStatus.Confirmed));
        }
    }

    [Test]
    public async Task Event_form_rejects_oversized_venue_and_map_url_with_validation_not_500()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var org = factory.CreateNoRedirectClient();
        await org.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var startLocal = DateTime.UtcNow.AddHours(8).AddDays(15);
        using var resp = await org.PostFormAsync(
            "/Organizations/Events/Create",
            new Dictionary<string, string>
            {
                ["Title"] = "Length Guard Event",
                ["Description"] = "Testing that oversized Venue and VenueMapUrl are rejected cleanly.",
                ["Category"] = nameof(EventCategory.Workshop),
                ["EventType"] = nameof(EventType.OnSite),
                ["StartDateLocal"] = startLocal.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
                ["EndDateLocal"] = startLocal.AddHours(2).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
                ["RegistrationDeadlineLocal"] = startLocal
                    .AddDays(-1)
                    .ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
                ["Venue"] = new string('V', 260),
                ["VenueMapUrl"] = "https://maps.example.com/" + new string('a', 500),
                ["Capacity"] = "20",
            },
            tokenFromPage: "/Organizations/Events/Create"
        );

        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Role_aware_root_redirects_and_seeder_refuses_staging()
    {
        using var factory = new CCIScoveryWebApplicationFactory();

        using var anon = factory.CreateNoRedirectClient();
        using var anonHome = await anon.GetAsync("/");
        Assert.That(anonHome.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(anonHome.Headers.TryGetValues("Content-Security-Policy", out var cspValues), Is.True);
        var csp = string.Join(" ", cspValues!);
        Assert.That(csp, Does.Contain("default-src 'self'"));
        Assert.That(csp, Does.Contain("script-src 'self'"));
        Assert.That(csp, Does.Contain("style-src 'self'"));
        Assert.That(csp, Does.Contain("frame-ancestors 'none'"));
        Assert.That(csp, Does.Contain("object-src 'none'"));
        Assert.That(csp, Does.Not.Contain("'unsafe-inline'"));
        Assert.That(csp, Does.Not.Contain("'unsafe-eval'"));
        Assert.That(anonHome.Headers.Contains("Cross-Origin-Opener-Policy"), Is.True);
        Assert.That(anonHome.Headers.Contains("Cross-Origin-Resource-Policy"), Is.True);

        var anonHomeHtml = await anonHome.Content.ReadAsStringAsync();
        Assert.That(anonHomeHtml, Does.Not.Contain("style=\"").IgnoreCase);

        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var adminHome = await admin.GetAsync("/");
        Assert.That(adminHome.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(adminHome.Headers.Location!.OriginalString, Is.EqualTo("/Admin"));

        using var org = factory.CreateNoRedirectClient();
        await org.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var orgHome = await org.GetAsync("/");
        Assert.That(orgHome.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(orgHome.Headers.Location!.OriginalString, Is.EqualTo("/Organizations/Manage"));

        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var studentHome = await student.GetAsync("/");
        Assert.That(studentHome.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(studentHome.Headers.Location!.OriginalString, Is.EqualTo("/Events"));

        // Verify DemoDataSeeder refuses SeedDemoData in Staging.
        using var unseededFactory = CCIScoveryWebApplicationFactory.CreateUnseeded();
        var rootPath = unseededFactory.Services.GetRequiredService<IHostEnvironment>().ContentRootPath;
        var initializer = new DatabaseInitializer(
            unseededFactory.Services,
            Options.Create(new DatabaseOptions { SeedDemoData = true }),
            new StagingHostEnvironment(rootPath),
            NullLogger<DatabaseInitializer>.Instance
        );
        await initializer.StartAsync(CancellationToken.None);

        using var scope = unseededFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(await db.Users.CountAsync(), Is.EqualTo(0));
    }

    [Test]
    public async Task Seo_endpoints_robots_sitemap_noindex_and_json_ld_work()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        using var robots = await client.GetAsync("/robots.txt");
        Assert.That(robots.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await robots.Content.ReadAsStringAsync(), Does.Contain("Disallow: /Admin/"));

        using var sitemap = await client.GetAsync("/sitemap.xml");
        Assert.That(sitemap.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await sitemap.Content.ReadAsStringAsync(), Does.Contain("<urlset"));

        var loginHtml = await client.GetStringAsync("/Auth/Login");
        Assert.That(loginHtml, Does.Contain("name=\"robots\" content=\"noindex, nofollow\""));

        int eventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            eventId = await db.Events.Where(e => e.Status == EventStatus.Approved).Select(e => e.EventId).FirstAsync();
        }

        var detailsHtml = await client.GetStringAsync($"/Events/Details/{eventId}");
        Assert.That(detailsHtml, Does.Contain("application/ld+json"));
        Assert.That(detailsHtml, Does.Contain("https://schema.org"));
        Assert.That(detailsHtml, Does.Contain("rel=\"canonical\""));

        // Ensure JSON-LD payload parses cleanly.
        const string marker = "<script type=\"application/ld+json\">";
        var start = detailsHtml.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var end = detailsHtml.IndexOf("</script>", start, StringComparison.Ordinal);
        var json = detailsHtml[start..end].Replace("<\\/", "</", StringComparison.Ordinal);
        using var doc = JsonDocument.Parse(json);
        Assert.That(doc.RootElement.GetProperty("@type").GetString(), Is.EqualTo("Event"));
    }

    [Test]
    public async Task Landing_page_omits_browse_events_buttons_and_brand_links_point_to_root_for_guests()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var guest = factory.CreateNoRedirectClient();

        var landingHtml = await guest.GetStringAsync("/");
        Assert.That(landingHtml, Does.Not.Contain("Browse events"));
        Assert.That(landingHtml, Does.Contain("<a class=\"navbar-brand\" href=\"/\">"));
        Assert.That(landingHtml, Does.Contain("<a class=\"cci-footer-brand\" href=\"/\">"));

        var loginHtml = await guest.GetStringAsync("/Auth/Login");
        Assert.That(loginHtml, Does.Not.Contain("cci-public-header"));

        var registerHtml = await guest.GetStringAsync("/Auth/Register");
        Assert.That(registerHtml, Does.Not.Contain("cci-public-header"));

        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var logout = await student.PostFormAsync("/Auth/Logout", new Dictionary<string, string>(), "/Events");
        Assert.That(logout.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(logout.Headers.Location!.OriginalString, Is.EqualTo("/"));
    }

    [Test]
    public async Task Pages_load_only_required_feature_stylesheets_and_handle_empty_search_cleanly()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var guest = factory.CreateNoRedirectClient();

        using var landingResp = await guest.GetAsync("/");
        Assert.That(landingResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var landingHtml = await landingResp.Content.ReadAsStringAsync();
        Assert.That(landingHtml, Does.Contain("/css/events.css").IgnoreCase);
        Assert.That(landingHtml, Does.Not.Contain("/css/operations.css").IgnoreCase);

        using var emptySearchResp = await guest.GetAsync("/Events?Search=__no_matching_event_xyz__");
        Assert.That(emptySearchResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var adminResp = await admin.GetAsync("/Admin");
        Assert.That(adminResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var adminHtml = await adminResp.Content.ReadAsStringAsync();
        Assert.That(adminHtml, Does.Contain("/css/operations.css").IgnoreCase);
        Assert.That(adminHtml, Does.Not.Contain("/css/events.css").IgnoreCase);
    }

    [Test]
    public async Task Sample_events_seeder_is_idempotent_and_creates_no_demo_credentials()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        db.Registrations.RemoveRange(db.Registrations);
        db.Bookmarks.RemoveRange(db.Bookmarks);
        db.Events.RemoveRange(db.Events);
        db.Users.RemoveRange(db.Users);
        await db.SaveChangesAsync();

        await DemoDataSeeder.EnsureBootstrapAdminAsync(
            factory.Services,
            "prod.admin@example.test",
            "Strong@Pass123!",
            "Production Admin"
        );

        await DemoDataSeeder.EnsureSampleEventsAsync(factory.Services);
        await DemoDataSeeder.EnsureSampleEventsAsync(factory.Services);

        var events = await db.Events.AsNoTracking().ToListAsync();
        Assert.That(events.Count, Is.EqualTo(6));
        Assert.That(events.Count(e => e.Status == EventStatus.Approved), Is.EqualTo(5));
        Assert.That(
            events,
            Has.One.Matches<CCIScovery.Web.Models.Event>(e =>
                e.Status == EventStatus.PendingApproval && e.Title == DemoDataSeeder.PendingEventTitle
            )
        );
        Assert.That(await users.FindByEmailAsync(DemoDataSeeder.AdminEmail), Is.Null);
        Assert.That(await users.FindByEmailAsync(DemoDataSeeder.OrganizerEmail), Is.Null);
        Assert.That(await users.FindByEmailAsync(DemoDataSeeder.StudentEmail), Is.Null);
    }

    private sealed class StagingHostEnvironment(string contentRootPath) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Staging;
        public string ApplicationName { get; set; } = "CCIScovery.Web";
        public string ContentRootPath { get; set; } = contentRootPath;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Test]
    public async Task Security_stamp_validator_rejects_stale_cookie_without_in_memory_tracker_and_on_logout()
    {
        using var parent = new CCIScoveryWebApplicationFactory();
        using var factory = parent.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero)
            )
        );

        const string email = "stamp.check@example.test";
        const string pass = "StampCheck@123!";
        int userId;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = "Stamp Check User",
            };
            Assert.That((await users.CreateAsync(user, pass)).Succeeded, Is.True);
            Assert.That((await users.AddToRoleAsync(user, AppRoles.Student)).Succeeded, Is.True);
            userId = user.Id;
        }

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await client.LoginAsync(email, pass);

        // Rotate security stamp directly WITHOUT calling RoleRevocationTracker.MarkRevoked
        // (simulates >2-minute IMemoryCache TTL expiry, app restart, or multi-instance scale-out).
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture));
            Assert.That(user, Is.Not.Null);
            Assert.That((await users.UpdateSecurityStampAsync(user)).Succeeded, Is.True);
        }

        using var afterStampRotation = await client.GetAsync("/Registrations/Mine");
        Assert.That(afterStampRotation.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(afterStampRotation.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        // Verify Logout also revokes the cookie server-side against replay.
        using var student2 = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var loginResp = await student2.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var capturedAuthCookie = loginResp
            .Headers.GetValues("Set-Cookie")
            .First(c => c.StartsWith(".CCIScovery.Auth=", StringComparison.Ordinal))
            .Split(';', 2)[0];

        var csrf = await student2.GetAntiforgeryTokenAsync("/Events");
        using var beforeLogout = await student2.GetAsync("/Registrations/Mine");
        Assert.That(beforeLogout.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var logoutResp = await student2.PostFormAsync(
            "/Auth/Logout",
            new Dictionary<string, string> { ["__RequestVerificationToken"] = csrf },
            "/Events"
        );
        Assert.That(logoutResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        // Replay the pre-logout auth cookie from a fresh cookieless client; server must reject it.
        using var replayClient = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false }
        );
        using var replayReq = new HttpRequestMessage(HttpMethod.Get, "/Registrations/Mine");
        replayReq.Headers.Add("Cookie", capturedAuthCookie);
        using var afterLogout = await replayClient.SendAsync(replayReq);
        Assert.That(afterLogout.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(afterLogout.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));
    }

    [Test]
    public async Task Bootstrap_admin_seeder_refuses_to_promote_pre_registered_student_account()
    {
        using var factory = CCIScoveryWebApplicationFactory.CreateUnseeded();
        const string targetEmail = "pre.registered.admin@example.test";

        using (var regClient = factory.CreateNoRedirectClient())
        {
            using var regResp = await regClient.PostFormAsync(
                "/Auth/Register",
                new Dictionary<string, string>
                {
                    ["FullName"] = "Attacker PreRegistered",
                    ["Email"] = targetEmail,
                    ["Password"] = "Attacker@Pass123!",
                    ["ConfirmPassword"] = "Attacker@Pass123!",
                    ["AcceptTerms"] = "true",
                },
                "/Auth/Register"
            );
            Assert.That(regResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        await DemoDataSeeder.EnsureBootstrapAdminAsync(
            factory.Services,
            targetEmail,
            "StrongBootstrap@Pass123!",
            "Bootstrap Admin"
        );

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(targetEmail);
        Assert.That(user, Is.Not.Null);
        Assert.That(await users.IsInRoleAsync(user, AppRoles.Administrator), Is.False);
        Assert.That(await users.IsInRoleAsync(user, AppRoles.Student), Is.True);
    }

    [Test]
    public async Task Malformed_multipart_login_returns_400_and_spoofed_forwarded_headers_are_ignored()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        // SEC-05: Malformed multipart/form-data must return 400 Bad Request, never 500.
        using var malformedReq = new HttpRequestMessage(HttpMethod.Post, "/Auth/Login")
        {
            Content = new StringContent("not-a-valid-multipart-body"),
        };
        malformedReq.Content.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data");
        using var malformedResp = await client.SendAsync(malformedReq);
        Assert.That(malformedResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // SEC-02: Non-Azure host must retain default loopback-only proxy trust (KnownIPNetworks/KnownProxies not cleared).
        var fwdOptions = factory
            .Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>>()
            .Value;
        Assert.That(fwdOptions.KnownProxies.Count > 0 || fwdOptions.KnownIPNetworks.Count > 0, Is.True);
    }

    [Test]
    public async Task Attendance_blocks_draft_event_scan_and_ended_event_checkin_and_org_rejects_invalid_enum()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        int draftEventId;
        int endedEventId;
        string endedToken = "ABCDEF0123456789ABCDEF0123456789";

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var organizer = await db
                .Users.Where(u => u.Email == DemoDataSeeder.OrganizerEmail)
                .Select(u => new { u.Id, u.OrganizationId })
                .SingleAsync();
            var orgId = organizer.OrganizationId!.Value;
            var studentId = await db
                .Users.Where(u => u.Email == DemoDataSeeder.StudentEmail)
                .Select(u => u.Id)
                .FirstAsync();

            var draftEvent = new Event
            {
                OrganizationId = orgId,
                CreatedByUserId = organizer.Id,
                Title = "Draft Scan Blocked Event",
                Description = "Draft event should not be scannable.",
                Category = EventCategory.Workshop,
                EventType = EventType.OnSite,
                StartDateUtc = DateTime.UtcNow.AddDays(3),
                EndDateUtc = DateTime.UtcNow.AddDays(3).AddHours(2),
                RegistrationDeadlineUtc = DateTime.UtcNow.AddDays(2),
                Venue = "Room 101",
                Capacity = 30,
                Status = EventStatus.Draft,
            };
            var endedEvent = new Event
            {
                OrganizationId = orgId,
                CreatedByUserId = organizer.Id,
                Title = "Ended CheckIn Blocked Event",
                Description = "Ended event should reject check-in.",
                Category = EventCategory.Seminar,
                EventType = EventType.OnSite,
                StartDateUtc = DateTime.UtcNow.AddDays(-3),
                EndDateUtc = DateTime.UtcNow.AddDays(-2),
                RegistrationDeadlineUtc = DateTime.UtcNow.AddDays(-4),
                Venue = "Room 102",
                Capacity = 30,
                Status = EventStatus.Approved,
            };
            db.Events.AddRange(draftEvent, endedEvent);
            await db.SaveChangesAsync();
            draftEventId = draftEvent.EventId;
            endedEventId = endedEvent.EventId;

            db.Registrations.Add(
                new Registration
                {
                    EventId = endedEventId,
                    UserId = studentId,
                    Status = RegistrationStatus.Confirmed,
                    AttendanceStatus = AttendanceStatus.Pending,
                    CheckInToken = endedToken,
                    RegisteredAtUtc = DateTime.UtcNow.AddDays(-5),
                }
            );
            await db.SaveChangesAsync();
        }

        using var org = factory.CreateNoRedirectClient();
        await org.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        // SEC-11: Draft event cannot be opened in Attendance/Scan.
        using var draftScan = await org.GetAsync($"/Attendance/Scan/{draftEventId}");
        Assert.That(draftScan.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        // SEC-11: Ended event rejects CheckIn.
        using var checkInResp = await org.PostFormAsync(
            "/Attendance/CheckIn",
            new Dictionary<string, string>
            {
                ["eventId"] = endedEventId.ToString(CultureInfo.InvariantCulture),
                ["token"] = endedToken,
            },
            $"/Attendance/Scan/{endedEventId}"
        );
        Assert.That(checkInResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var reg = await db.Registrations.SingleAsync(r => r.EventId == endedEventId);
            Assert.That(reg.AttendanceStatus, Is.EqualTo(AttendanceStatus.Pending));
        }

        // SEC-14: Invalid enum values (999) fail validation on CreateEvent.
        var futureStart = DateTime.UtcNow.AddDays(14);
        using var invalidEnumResp = await org.PostFormAsync(
            "/Organizations/Events/Create",
            new Dictionary<string, string>
            {
                ["Title"] = "Valid Event Title",
                ["Description"] = "Valid event description with enough characters.",
                ["Category"] = "999",
                ["EventType"] = "999",
                ["StartDateLocal"] = futureStart.ToString("yyyy-MM-dd'T'09:00", CultureInfo.InvariantCulture),
                ["EndDateLocal"] = futureStart.ToString("yyyy-MM-dd'T'11:00", CultureInfo.InvariantCulture),
                ["RegistrationDeadlineLocal"] = futureStart
                    .AddDays(-1)
                    .ToString("yyyy-MM-dd'T'18:00", CultureInfo.InvariantCulture),
                ["Venue"] = "Main Hall",
                ["Capacity"] = "25",
            },
            "/Organizations/Events/Create"
        );
        Assert.That(invalidEnumResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var invalidEnumHtml = await invalidEnumResp.Content.ReadAsStringAsync();
        Assert.That(invalidEnumHtml, Does.Contain("field-validation-error"));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.That(await db.Events.AnyAsync(e => e.Title == "Valid Event Title"), Is.False);
        }
    }

    [Test]
    public async Task Suspended_organization_events_and_logos_are_hidden_across_public_and_student_endpoints()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var visitor = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();
        using var organizer = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        // Upload AWSCC logo while verified, then bookmark an AWSCC event.
        using (var logoContent = new MultipartFormDataContent())
        {
            logoContent.Add(
                new StringContent(await organizer.GetAntiforgeryTokenAsync("/Organizations/Profile")),
                "__RequestVerificationToken"
            );
            var png = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="
            );
            var img = new ByteArrayContent(png);
            img.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            logoContent.Add(img, "image", "logo.png");
            using var uploadResp = await organizer.PostAsync("/Organizations/Logo", logoContent);
            Assert.That(uploadResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        int awsccId;
        int awsccEventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var org = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
            awsccId = org.OrganizationId;
            awsccEventId = await db
                .Events.Where(e =>
                    e.OrganizationId == awsccId && e.Status == EventStatus.Approved && e.EndDateUtc > DateTime.UtcNow
                )
                .Select(e => e.EventId)
                .FirstAsync();
        }

        await student.PostFormAsync(
            "/Bookmarks/Toggle",
            new Dictionary<string, string> { ["eventId"] = awsccEventId.ToString(CultureInfo.InvariantCulture) },
            $"/Events/Details/{awsccEventId}"
        );

        // Suspend AWSCC.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var org = await db.Organizations.SingleAsync(o => o.OrganizationId == awsccId);
            org.Status = OrganizationStatus.Suspended;
            await db.SaveChangesAsync();
        }

        Assert.That(
            (await visitor.GetAsync($"/Events/Details/{awsccEventId}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );
        Assert.That(
            (await student.GetAsync($"/Profile/Logos/{awsccId}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );
        Assert.That((await organizer.GetAsync("/Organizations/Logo")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await visitor.GetStringAsync("/sitemap.xml"), Does.Not.Contain($"/Events/Details/{awsccEventId}"));

        // Creating registration fails with 404; removing existing bookmark still succeeds.
        using var regResp = await student.PostFormAsync(
            "/Registrations/Create",
            new Dictionary<string, string> { ["eventId"] = awsccEventId.ToString(CultureInfo.InvariantCulture) },
            "/Events"
        );
        Assert.That(regResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        using var removeBookmarkResp = await student.PostFormAsync(
            "/Bookmarks/Toggle",
            new Dictionary<string, string> { ["eventId"] = awsccEventId.ToString(CultureInfo.InvariantCulture) },
            "/Bookmarks/Mine"
        );
        Assert.That(removeBookmarkResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        // Adding a new bookmark on a suspended org event returns 404.
        using var addBookmarkResp = await student.PostFormAsync(
            "/Bookmarks/Toggle",
            new Dictionary<string, string> { ["eventId"] = awsccEventId.ToString(CultureInfo.InvariantCulture) },
            "/Bookmarks/Mine"
        );
        Assert.That(addBookmarkResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Error_endpoint_clamps_invalid_codes_and_output_cache_varies_by_host()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        Assert.That((await client.GetAsync("/Error/404")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await client.GetAsync("/Error/200")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await client.GetAsync("/Error/999")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var rateLimited = await client.GetAsync("/Error/429");
        Assert.That(rateLimited.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(await rateLimited.Content.ReadAsStringAsync(), Does.Contain("cci-rate-limit-pass"));

        using var reqA = new HttpRequestMessage(HttpMethod.Get, "/sitemap.xml");
        reqA.Headers.Host = "localhost";
        using var respA = await client.SendAsync(reqA);
        Assert.That(respA.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await respA.Content.ReadAsStringAsync(), Does.Contain("localhost"));

        using var reqB = new HttpRequestMessage(HttpMethod.Get, "/sitemap.xml");
        reqB.Headers.Host = "127.0.0.1";
        using var respB = await client.SendAsync(reqB);
        Assert.That(respB.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await respB.Content.ReadAsStringAsync(), Does.Contain("127.0.0.1"));
    }

    [TestCase("//evil.example/phish")]
    [TestCase("javascript:alert(1)")]
    public async Task Login_ignores_protocol_relative_and_javascript_return_urls(string maliciousReturnUrl)
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        var token = await client.GetAntiforgeryTokenAsync("/Auth/Login");

        using var resp = await client.PostAsync(
            "/Auth/Login",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["Email"] = DemoDataSeeder.StudentEmail,
                    ["Password"] = DemoDataSeeder.StudentPassword,
                    ["ReturnUrl"] = maliciousReturnUrl,
                    ["__RequestVerificationToken"] = token,
                }
            )
        );
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(resp.Headers.Location!.OriginalString, Is.EqualTo("/Events"));
    }
}
