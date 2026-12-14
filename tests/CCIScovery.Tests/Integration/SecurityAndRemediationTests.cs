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

public sealed class SecurityAndRemediationTests
{
    [Theory]
    [InlineData("/Admin")]
    [InlineData("/Admin/Events/Pending")]
    [InlineData("/Admin/Events/Approved")]
    [InlineData("/Admin/Events/Details/1")]
    [InlineData("/Admin/Organizations")]
    [InlineData("/Admin/Users")]
    [InlineData("/Organizations/Manage")]
    [InlineData("/Organizations/Events/Create")]
    [InlineData("/Organizations/Events/Edit/1")]
    [InlineData("/Organizations/Events/Participants/1")]
    [InlineData("/Organizations/Profile")]
    [InlineData("/Organizations/Logo")]
    [InlineData("/Profile")]
    [InlineData("/Profile/Photo")]
    [InlineData("/Profile/Logos/1")]
    [InlineData("/Registrations/Mine")]
    [InlineData("/Bookmarks/Mine")]
    [InlineData("/Schedule")]
    [InlineData("/Attendance/Ticket/1")]
    [InlineData("/Attendance/Scan/1")]
    public async Task Anonymous_requests_to_protected_routes_redirect_to_login(string path)
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Auth/Login", response.Headers.Location!.OriginalString);
    }

    [Fact]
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
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/Events")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync($"/Events/Details/{approvedEventId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/Profile")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync("/Profile/Photo")).StatusCode);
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
            Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
            Assert.Contains("/Auth/AccessDenied", resp.Headers.Location!.OriginalString);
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
            Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
            Assert.Contains("/Auth/AccessDenied", resp.Headers.Location!.OriginalString);
        }

        var orgManageHtml = await org.GetStringAsync("/Organizations/Manage");
        Assert.DoesNotContain("Browse events", orgManageHtml);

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
            Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
            Assert.Contains("/Auth/AccessDenied", resp.Headers.Location!.OriginalString);
        }

        var adminDashboardHtml = await admin.GetStringAsync("/Admin");
        Assert.DoesNotContain("Browse events", adminDashboardHtml);
        Assert.DoesNotContain("Organizer workspace", adminDashboardHtml);
    }

    [Fact]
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
            Assert.True((await users.CreateAsync(user, secondAdminPass)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, AppRoles.Administrator)).Succeeded);
            secondAdminId = user.Id;
        }

        using var secondAdminClient = factory.CreateNoRedirectClient();
        await secondAdminClient.LoginAsync(secondAdminEmail, secondAdminPass);
        using var beforeDemotion = await secondAdminClient.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.OK, beforeDemotion.StatusCode);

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
        Assert.Equal(HttpStatusCode.Redirect, demote.StatusCode);

        // Existing cookie must be rejected immediately on the very next request.
        using var afterDemotion = await secondAdminClient.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.Redirect, afterDemotion.StatusCode);
        Assert.Contains("/Auth/Login", afterDemotion.Headers.Location!.OriginalString);
    }

    [Fact]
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

        Assert.NotNull(throttled);
        Assert.True(throttled.Headers.Contains("Retry-After"));
        var html = await throttled.Content.ReadAsStringAsync();
        Assert.Contains("Please wait a moment", html);
        Assert.Contains("cci-rate-limit-pass", html);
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
        Assert.Equal(HttpStatusCode.TooManyRequests, apiResp.StatusCode);
        Assert.Equal("text/plain", apiResp.Content.Headers.ContentType?.MediaType);

        // Campus NAT peer on the same IP logging in with a different email is NOT blocked.
        using var peer = factory.CreateNoRedirectClient();
        using var peerResp = await peer.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        Assert.Equal(HttpStatusCode.Redirect, peerResp.StatusCode);
    }

    [Fact]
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

        Assert.Contains("Invalid email or password.", lockedBody);
        Assert.Contains("Invalid email or password.", unknownBody);
        Assert.DoesNotContain("locked", lockedBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Authenticated_responses_set_no_store_on_dynamic_pages_only_and_not_on_static_assets()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        using var dynamicResp = await client.GetAsync("/Admin/Users");
        Assert.Equal(HttpStatusCode.OK, dynamicResp.StatusCode);
        var dynCc = dynamicResp.Headers.CacheControl?.ToString() ?? string.Empty;
        Assert.Contains("no-store", dynCc, StringComparison.OrdinalIgnoreCase);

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
            Assert.Equal(HttpStatusCode.OK, staticResp.StatusCode);
            var staticCc = staticResp.Headers.CacheControl?.ToString() ?? string.Empty;
            Assert.DoesNotContain("no-store", staticCc, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("public", staticCc, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Authenticated_users_are_bounced_from_login_and_register_and_register_preserves_local_return_url()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        using var loginGet = await student.GetAsync("/Auth/Login");
        Assert.Equal(HttpStatusCode.Redirect, loginGet.StatusCode);
        Assert.Equal("/Events", loginGet.Headers.Location!.OriginalString);

        using var registerGet = await student.GetAsync("/Auth/Register");
        Assert.Equal(HttpStatusCode.Redirect, registerGet.StatusCode);
        Assert.Equal("/Events", registerGet.Headers.Location!.OriginalString);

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
        Assert.Equal(HttpStatusCode.Redirect, localReg.StatusCode);
        Assert.Equal("/Schedule", localReg.Headers.Location!.OriginalString);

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
        Assert.Equal(HttpStatusCode.Redirect, openRedirectReg.StatusCode);
        Assert.DoesNotContain("evil.example", openRedirectReg.Headers.Location!.OriginalString);
    }

    [Fact]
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
        Assert.Equal(HttpStatusCode.Redirect, cancelResp.StatusCode);
        Assert.Contains(
            "Checked-in registrations cannot be cancelled.",
            await student.GetStringAsync("/Registrations/Mine")
        );

        using var endedCancelResp = await student.PostFormAsync(
            $"/Registrations/Cancel/{endedEventRegId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Events"
        );
        Assert.Equal(HttpStatusCode.Redirect, endedCancelResp.StatusCode);
        Assert.Contains(
            "Registrations cannot be cancelled after the event has ended.",
            await student.GetStringAsync("/Registrations/Mine")
        );

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var checkedInReg = await db
                .Registrations.AsNoTracking()
                .SingleAsync(r => r.RegistrationId == checkedInRegId);
            var endedReg = await db.Registrations.AsNoTracking().SingleAsync(r => r.RegistrationId == endedEventRegId);
            Assert.Equal(RegistrationStatus.Confirmed, checkedInReg.Status);
            Assert.Equal(RegistrationStatus.Confirmed, endedReg.Status);
        }
    }

    [Fact]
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

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    [Fact]
    public async Task Role_aware_root_redirects_and_seeder_refuses_staging()
    {
        using var factory = new CCIScoveryWebApplicationFactory();

        using var anon = factory.CreateNoRedirectClient();
        using var anonHome = await anon.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, anonHome.StatusCode);
        Assert.True(anonHome.Headers.TryGetValues("Content-Security-Policy", out var cspValues));
        var csp = string.Join(" ", cspValues);
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("script-src 'self'", csp);
        Assert.Contains("style-src 'self'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.DoesNotContain("'unsafe-inline'", csp);
        Assert.DoesNotContain("'unsafe-eval'", csp);
        Assert.True(anonHome.Headers.Contains("Cross-Origin-Opener-Policy"));
        Assert.True(anonHome.Headers.Contains("Cross-Origin-Resource-Policy"));

        var anonHomeHtml = await anonHome.Content.ReadAsStringAsync();
        Assert.DoesNotContain("style=\"", anonHomeHtml, StringComparison.OrdinalIgnoreCase);

        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var adminHome = await admin.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, adminHome.StatusCode);
        Assert.Equal("/Admin", adminHome.Headers.Location!.OriginalString);

        using var org = factory.CreateNoRedirectClient();
        await org.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var orgHome = await org.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, orgHome.StatusCode);
        Assert.Equal("/Organizations/Manage", orgHome.Headers.Location!.OriginalString);

        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var studentHome = await student.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, studentHome.StatusCode);
        Assert.Equal("/Events", studentHome.Headers.Location!.OriginalString);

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
        Assert.Equal(0, await db.Users.CountAsync());
    }

    [Fact]
    public async Task Seo_endpoints_robots_sitemap_noindex_and_json_ld_work()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        using var robots = await client.GetAsync("/robots.txt");
        Assert.Equal(HttpStatusCode.OK, robots.StatusCode);
        Assert.Contains("Disallow: /Admin/", await robots.Content.ReadAsStringAsync());

        using var sitemap = await client.GetAsync("/sitemap.xml");
        Assert.Equal(HttpStatusCode.OK, sitemap.StatusCode);
        Assert.Contains("<urlset", await sitemap.Content.ReadAsStringAsync());

        var loginHtml = await client.GetStringAsync("/Auth/Login");
        Assert.Contains("name=\"robots\" content=\"noindex, nofollow\"", loginHtml);

        int eventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            eventId = await db.Events.Where(e => e.Status == EventStatus.Approved).Select(e => e.EventId).FirstAsync();
        }

        var detailsHtml = await client.GetStringAsync($"/Events/Details/{eventId}");
        Assert.Contains("application/ld+json", detailsHtml);
        Assert.Contains("https://schema.org", detailsHtml);
        Assert.Contains("rel=\"canonical\"", detailsHtml);

        // Ensure JSON-LD payload parses cleanly.
        const string marker = "<script type=\"application/ld+json\">";
        var start = detailsHtml.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var end = detailsHtml.IndexOf("</script>", start, StringComparison.Ordinal);
        var json = detailsHtml[start..end].Replace("<\\/", "</", StringComparison.Ordinal);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("Event", doc.RootElement.GetProperty("@type").GetString());
    }

    [Fact]
    public async Task Landing_page_omits_browse_events_buttons_and_brand_links_point_to_root_for_guests()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var guest = factory.CreateNoRedirectClient();

        var landingHtml = await guest.GetStringAsync("/");
        Assert.DoesNotContain("Browse events", landingHtml);
        Assert.Contains("<a class=\"navbar-brand\" href=\"/\">", landingHtml);
        Assert.Contains("<a class=\"cci-footer-brand\" href=\"/\">", landingHtml);

        var loginHtml = await guest.GetStringAsync("/Auth/Login");
        Assert.DoesNotContain("cci-public-header", loginHtml);

        var registerHtml = await guest.GetStringAsync("/Auth/Register");
        Assert.DoesNotContain("cci-public-header", registerHtml);

        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var logout = await student.PostFormAsync("/Auth/Logout", new Dictionary<string, string>(), "/Events");
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.Equal("/", logout.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Pages_load_only_required_feature_stylesheets_and_handle_empty_search_cleanly()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var guest = factory.CreateNoRedirectClient();

        using var landingResp = await guest.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, landingResp.StatusCode);
        var landingHtml = await landingResp.Content.ReadAsStringAsync();
        Assert.Contains("/css/events.css", landingHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/css/operations.css", landingHtml, StringComparison.OrdinalIgnoreCase);

        using var emptySearchResp = await guest.GetAsync("/Events?Search=__no_matching_event_xyz__");
        Assert.Equal(HttpStatusCode.OK, emptySearchResp.StatusCode);

        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var adminResp = await admin.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.OK, adminResp.StatusCode);
        var adminHtml = await adminResp.Content.ReadAsStringAsync();
        Assert.Contains("/css/operations.css", adminHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/css/events.css", adminHtml, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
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
        Assert.Equal(6, events.Count);
        Assert.Equal(5, events.Count(e => e.Status == EventStatus.Approved));
        Assert.Single(events, e =>
            e.Status == EventStatus.PendingApproval && e.Title == DemoDataSeeder.PendingEventTitle
        );
        Assert.Null(await users.FindByEmailAsync(DemoDataSeeder.AdminEmail));
        Assert.Null(await users.FindByEmailAsync(DemoDataSeeder.OrganizerEmail));
        Assert.Null(await users.FindByEmailAsync(DemoDataSeeder.StudentEmail));
    }

    private sealed class StagingHostEnvironment(string contentRootPath) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Staging;
        public string ApplicationName { get; set; } = "CCIScovery.Web";
        public string ContentRootPath { get; set; } = contentRootPath;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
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
            Assert.True((await users.CreateAsync(user, pass)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, AppRoles.Student)).Succeeded);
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
            Assert.NotNull(user);
            Assert.True((await users.UpdateSecurityStampAsync(user)).Succeeded);
        }

        using var afterStampRotation = await client.GetAsync("/Registrations/Mine");
        Assert.Equal(HttpStatusCode.Redirect, afterStampRotation.StatusCode);
        Assert.Contains("/Auth/Login", afterStampRotation.Headers.Location!.OriginalString);

        // Verify Logout also revokes the cookie server-side against replay.
        using var student2 = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var loginResp = await student2.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var capturedAuthCookie = loginResp
            .Headers.GetValues("Set-Cookie")
            .First(c => c.StartsWith(".CCIScovery.Auth=", StringComparison.Ordinal))
            .Split(';', 2)[0];

        var csrf = await student2.GetAntiforgeryTokenAsync("/Events");
        using var beforeLogout = await student2.GetAsync("/Registrations/Mine");
        Assert.Equal(HttpStatusCode.OK, beforeLogout.StatusCode);

        using var logoutResp = await student2.PostFormAsync(
            "/Auth/Logout",
            new Dictionary<string, string> { ["__RequestVerificationToken"] = csrf },
            "/Events"
        );
        Assert.Equal(HttpStatusCode.Redirect, logoutResp.StatusCode);

        // Replay the pre-logout auth cookie from a fresh cookieless client; server must reject it.
        using var replayClient = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false }
        );
        using var replayReq = new HttpRequestMessage(HttpMethod.Get, "/Registrations/Mine");
        replayReq.Headers.Add("Cookie", capturedAuthCookie);
        using var afterLogout = await replayClient.SendAsync(replayReq);
        Assert.Equal(HttpStatusCode.Redirect, afterLogout.StatusCode);
        Assert.Contains("/Auth/Login", afterLogout.Headers.Location!.OriginalString);
    }

    [Fact]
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
            Assert.Equal(HttpStatusCode.Redirect, regResp.StatusCode);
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
        Assert.NotNull(user);
        Assert.False(await users.IsInRoleAsync(user, AppRoles.Administrator));
        Assert.True(await users.IsInRoleAsync(user, AppRoles.Student));
    }

    [Fact]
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
        Assert.Equal(HttpStatusCode.BadRequest, malformedResp.StatusCode);

        // SEC-02: Non-Azure host must retain default loopback-only proxy trust (KnownIPNetworks/KnownProxies not cleared).
        var fwdOptions = factory
            .Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>>()
            .Value;
        Assert.True(fwdOptions.KnownProxies.Count > 0 || fwdOptions.KnownIPNetworks.Count > 0);
    }

    [Fact]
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
        Assert.Equal(HttpStatusCode.NotFound, draftScan.StatusCode);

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
        Assert.Equal(HttpStatusCode.Redirect, checkInResp.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var reg = await db.Registrations.SingleAsync(r => r.EventId == endedEventId);
            Assert.Equal(AttendanceStatus.Pending, reg.AttendanceStatus);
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
        Assert.Equal(HttpStatusCode.OK, invalidEnumResp.StatusCode);
        var invalidEnumHtml = await invalidEnumResp.Content.ReadAsStringAsync();
        Assert.Contains("field-validation-error", invalidEnumHtml);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.Events.AnyAsync(e => e.Title == "Valid Event Title"));
        }
    }

    [Fact]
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
            Assert.Equal(HttpStatusCode.Redirect, uploadResp.StatusCode);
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

        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/Events/Details/{awsccEventId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/Profile/Logos/{awsccId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await organizer.GetAsync("/Organizations/Logo")).StatusCode);
        Assert.DoesNotContain($"/Events/Details/{awsccEventId}", await visitor.GetStringAsync("/sitemap.xml"));

        // Creating registration fails with 404; removing existing bookmark still succeeds.
        using var regResp = await student.PostFormAsync(
            "/Registrations/Create",
            new Dictionary<string, string> { ["eventId"] = awsccEventId.ToString(CultureInfo.InvariantCulture) },
            "/Events"
        );
        Assert.Equal(HttpStatusCode.NotFound, regResp.StatusCode);

        using var removeBookmarkResp = await student.PostFormAsync(
            "/Bookmarks/Toggle",
            new Dictionary<string, string> { ["eventId"] = awsccEventId.ToString(CultureInfo.InvariantCulture) },
            "/Bookmarks/Mine"
        );
        Assert.Equal(HttpStatusCode.Redirect, removeBookmarkResp.StatusCode);

        // Adding a new bookmark on a suspended org event returns 404.
        using var addBookmarkResp = await student.PostFormAsync(
            "/Bookmarks/Toggle",
            new Dictionary<string, string> { ["eventId"] = awsccEventId.ToString(CultureInfo.InvariantCulture) },
            "/Bookmarks/Mine"
        );
        Assert.Equal(HttpStatusCode.NotFound, addBookmarkResp.StatusCode);
    }

    [Fact]
    public async Task Error_endpoint_clamps_invalid_codes_and_output_cache_varies_by_host()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Error/404")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Error/200")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Error/999")).StatusCode);
        using var rateLimited = await client.GetAsync("/Error/429");
        Assert.Equal(HttpStatusCode.TooManyRequests, rateLimited.StatusCode);
        Assert.Contains("cci-rate-limit-pass", await rateLimited.Content.ReadAsStringAsync());

        using var reqA = new HttpRequestMessage(HttpMethod.Get, "/sitemap.xml");
        reqA.Headers.Host = "localhost";
        using var respA = await client.SendAsync(reqA);
        Assert.Equal(HttpStatusCode.OK, respA.StatusCode);
        Assert.Contains("localhost", await respA.Content.ReadAsStringAsync());

        using var reqB = new HttpRequestMessage(HttpMethod.Get, "/sitemap.xml");
        reqB.Headers.Host = "127.0.0.1";
        using var respB = await client.SendAsync(reqB);
        Assert.Equal(HttpStatusCode.OK, respB.StatusCode);
        Assert.Contains("127.0.0.1", await respB.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("//evil.example/phish")]
    [InlineData("javascript:alert(1)")]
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
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Equal("/Events", resp.Headers.Location!.OriginalString);
    }
}
