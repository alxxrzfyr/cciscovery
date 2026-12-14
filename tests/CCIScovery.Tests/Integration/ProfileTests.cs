using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class ProfileTests
{
    private static readonly byte[] Picture = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="
    );

    [Theory]
    [InlineData("/")]
    [InlineData("/Events")]
    public async Task Public_discovery_uses_the_same_board_without_student_actions(string url)
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var visitor = factory.CreateNoRedirectClient();
        var html = await visitor.GetStringAsync(url);
        Assert.Contains("cci-board-card", html);
        Assert.Contains("cci-board-details", html);
        Assert.Contains("/Events/Details/", html);
        Assert.DoesNotContain("cci-sheet-row", html);
        Assert.DoesNotContain("/Bookmarks/Toggle", html);
        Assert.DoesNotContain("/Registrations/Create", html);
        Assert.DoesNotContain("/Profile/Logos/", html);
        Assert.DoesNotContain(DemoDataSeeder.PendingEventTitle, html);
    }

    [Fact]
    public async Task Student_board_links_to_details_and_profile_updates_only_personal_fields()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var html = await student.GetStringAsync("/Events");
        Assert.Contains("cci-board-card", html);
        Assert.Contains("/Events/Details/", html);
        Assert.DoesNotContain(DemoDataSeeder.PendingEventTitle, html);
        Assert.Contains("/Bookmarks/Toggle", html);
        Assert.Contains("/Registrations/Create", html);
        Assert.Contains("/Profile", html);

        var fields = new Dictionary<string, string>
        {
            ["FullName"] = "  Updated Student  ",
            ["ProgramCode"] = " BSIT ",
            ["StudentId"] = "99999",
            ["Email"] = DemoDataSeeder.AdminEmail,
            ["OrganizationId"] = "1",
        };
        var response = await student.PostFormAsync("/Profile", fields, "/Profile");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("Updated Student", await student.GetStringAsync("/Profile"));
        fields["FullName"] = " ";
        response = await student.PostFormAsync("/Profile", fields, "/Profile");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.StudentEmail);
        Assert.Equal("Updated Student", account.FullName);
        Assert.Equal("BSIT", account.ProgramCode);
        Assert.Null(account.OrganizationId);
    }

    [Fact]
    public async Task Photo_is_private_and_invalid_upload_keeps_existing_image()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        const string path = "/Profile/Photo";
        Assert.Equal(HttpStatusCode.Redirect, (await student.GetAsync(path)).StatusCode);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        await UploadAsync(student, "/Profile", path, Picture);
        await UploadAsync(student, "/Profile", path, "incorrect signature"u8.ToArray());
        var photo = await student.GetAsync(path);
        Assert.False(photo.Headers.CacheControl?.NoStore ?? false);
        Assert.True(photo.Headers.CacheControl?.Private);
        Assert.Equal(Picture, await photo.Content.ReadAsByteArrayAsync());
        Assert.Contains("Remove photo", await student.GetStringAsync("/Profile"));
        await student.PostFormAsync(path, new Dictionary<string, string> { ["remove"] = "true" }, "/Profile");
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Logo_is_scoped_to_the_linked_organization_and_appears_on_the_student_board()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var organizer = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = await db.Organizations.Where(o => o.ShortCode == "AWSCC").Select(o => o.OrganizationId).SingleAsync();
        var url = "/Profile/Logos/" + id.ToString(CultureInfo.InvariantCulture);
        await UploadAsync(organizer, "/Organizations/Profile", "/Organizations/Logo", Picture);
        Assert.Equal(Picture, await organizer.GetByteArrayAsync("/Organizations/Logo"));
        Assert.Equal(Picture, await student.GetByteArrayAsync(url));
        Assert.Contains(url, await student.GetStringAsync("/Events"));
        await organizer.PostFormAsync(
            "/Organizations/Logo",
            new Dictionary<string, string> { ["remove"] = "true" },
            "/Organizations/Profile"
        );
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Profiles_enforce_roles_and_antiforgery()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var organizer = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        Assert.Contains("/Auth/AccessDenied", (await organizer.GetAsync("/Profile")).Headers.Location!.OriginalString);
        Assert.Contains(
            "/Auth/AccessDenied",
            (await organizer.GetAsync("/Profile/Photo")).Headers.Location!.OriginalString
        );
        Assert.Contains(
            "/Auth/AccessDenied",
            (await student.GetAsync("/Organizations/Logo")).Headers.Location!.OriginalString
        );
        Assert.Equal(HttpStatusCode.BadRequest, (await student.PostAsync("/Profile", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await student.PostAsync("/Profile/Photo", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await organizer.PostAsync("/Organizations/Logo", null)).StatusCode);
    }

    [Fact]
    public async Task Photo_is_revalidated_with_an_etag_instead_of_downloaded_on_every_view()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        await UploadAsync(student, "/Profile", "/Profile/Photo", Picture);

        using var first = await student.GetAsync("/Profile/Photo");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.False(first.Headers.CacheControl?.NoStore ?? false);
        Assert.True(first.Headers.CacheControl?.Private);
        Assert.NotNull(first.Headers.ETag);
        Assert.NotNull(first.Content.Headers.LastModified);

        using var conditional = new HttpRequestMessage(HttpMethod.Get, "/Profile/Photo");
        conditional.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        using var second = await student.SendAsync(conditional);
        Assert.Equal(HttpStatusCode.NotModified, second.StatusCode);

        // The page itself is never cached; only the image revalidates.
        using var page = await student.GetAsync("/Profile");
        Assert.True(page.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Photo_can_be_replaced_and_removed_while_a_previous_read_has_finished()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await UploadAsync(student, "/Profile", "/Profile/Photo", Picture);
            Assert.Equal(Picture, await student.GetByteArrayAsync("/Profile/Photo"));
        }
        await student.PostFormAsync(
            "/Profile/Photo",
            new Dictionary<string, string> { ["remove"] = "true" },
            "/Profile"
        );
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync("/Profile/Photo")).StatusCode);
    }

    [Fact]
    public async Task Profile_image_uploads_are_rate_limited_per_user()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        for (var upload = 0; upload < 10; upload++)
        {
            await UploadAsync(student, "/Profile", "/Profile/Photo", Picture);
        }

        using var content = new MultipartFormDataContent();
        content.Add(
            new StringContent(await student.GetAntiforgeryTokenAsync("/Profile")),
            "__RequestVerificationToken"
        );
        var image = new ByteArrayContent(Picture);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(image, "image", "sample.png");
        using var limited = await student.PostAsync("/Profile/Photo", content);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task Blank_optional_profile_fields_are_stored_as_null()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var fields = new Dictionary<string, string>
        {
            ["FullName"] = "Blank Fields",
            ["StudentNumber"] = " 2022-00001 ",
            ["ProgramCode"] = "BSIT",
        };
        Assert.Equal(HttpStatusCode.Redirect, (await student.PostFormAsync("/Profile", fields, "/Profile")).StatusCode);
        await AssertStoredAsync(factory, "2022-00001", "BSIT");

        fields["StudentNumber"] = "   ";
        fields["ProgramCode"] = "\t ";
        Assert.Equal(HttpStatusCode.Redirect, (await student.PostFormAsync("/Profile", fields, "/Profile")).StatusCode);
        await AssertStoredAsync(factory, null, null);
    }

    [Theory]
    [InlineData(true, "/Profile")]
    [InlineData(false, "/Organizations/Profile")]
    public async Task Profile_pages_use_no_inline_styles_so_the_style_src_self_policy_holds(bool student, string path)
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        await (
            student
                ? client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword)
                : client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword)
        );

        var html = await client.GetStringAsync(path);

        Assert.DoesNotMatch(new Regex(@"\sstyle\s*=", RegexOptions.IgnoreCase), html);
        Assert.DoesNotContain("<style", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Student_profile_renders_in_the_student_area_and_app_shell()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        var html = await student.GetStringAsync("/Profile");

        Assert.Contains("cci-area-student", html);
        Assert.Contains("cci-shell-app", html);
        Assert.DoesNotContain("cci-area-public", html);
        Assert.DoesNotContain("cci-public-header", html);
    }

    private static async Task AssertStoredAsync(
        CCIScoveryWebApplicationFactory factory,
        string? studentNumber,
        string? programCode
    )
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.Users.AsNoTracking().SingleAsync(u => u.Email == DemoDataSeeder.StudentEmail);
        Assert.Equal(studentNumber, account.StudentNumber);
        Assert.Equal(programCode, account.ProgramCode);
    }

    private static async Task UploadAsync(HttpClient client, string page, string path, byte[] bytes)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(await client.GetAntiforgeryTokenAsync(page)), "__RequestVerificationToken");
        content.Add(new StringContent("99999"), "OrganizationId");
        var image = new ByteArrayContent(bytes);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(image, "image", "sample.png");
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync(path, content)).StatusCode);
    }
}
