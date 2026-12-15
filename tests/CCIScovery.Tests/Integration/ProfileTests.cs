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
        using var organizer = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();
        using var visitor = factory.CreateNoRedirectClient();

        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        await UploadAsync(organizer, "/Organizations/Profile", "/Organizations/Logo", Picture);

        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var studentHtml = await student.GetStringAsync("/Events");
        Assert.Contains("/Logo", studentHtml);

        var html = await visitor.GetStringAsync(url);
        Assert.Contains("cci-board-card", html);
        Assert.Contains("cci-board-details", html);
        Assert.Contains("/Events/Details/", html);
        Assert.Contains("/Logo", html);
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
        var profileHtml = await student.GetStringAsync("/Profile");
        Assert.Contains("Updated Student", profileHtml);
        Assert.Contains("Student profile updated.", profileHtml);

        fields["FullName"] = new string('A', 121);
        using var overLengthResponse = await student.PostFormAsync("/Profile", fields, "/Profile");
        Assert.Equal(HttpStatusCode.OK, overLengthResponse.StatusCode);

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
        var publicLogoUrl = "/Organizations/" + id.ToString(CultureInfo.InvariantCulture) + "/Logo";
        await UploadAsync(organizer, "/Organizations/Profile", "/Organizations/Logo", Picture);
        Assert.Equal(Picture, await organizer.GetByteArrayAsync("/Organizations/Logo"));
        Assert.Equal(Picture, await student.GetByteArrayAsync(url));
        Assert.Equal(Picture, await student.GetByteArrayAsync(publicLogoUrl));
        Assert.Contains(publicLogoUrl, await student.GetStringAsync("/Events"));
        await organizer.PostFormAsync(
            "/Organizations/Logo",
            new Dictionary<string, string> { ["remove"] = "true" },
            "/Organizations/Profile"
        );
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync(publicLogoUrl)).StatusCode);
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
        Assert.True(first.Headers.CacheControl?.NoCache);
        Assert.True(first.Headers.CacheControl?.MustRevalidate);
        Assert.Contains("Cookie", first.Headers.Vary);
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
    public async Task Replacing_image_across_formats_updates_content_type_and_invalidates_old_etag()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01 };
        var webpBytes = "RIFF\x12\x00\x00\x00WEBP"u8.ToArray();

        await UploadAsync(student, "/Profile", "/Profile/Photo", Picture, "image/png", "avatar.png");
        using var pngResponse = await student.GetAsync("/Profile/Photo");
        Assert.Equal("image/png", pngResponse.Content.Headers.ContentType?.MediaType);
        var pngTag = pngResponse.Headers.ETag!;

        await UploadAsync(student, "/Profile", "/Profile/Photo", jpegBytes, "image/jpeg", "avatar.jpg");
        using var staleCheck = new HttpRequestMessage(HttpMethod.Get, "/Profile/Photo");
        staleCheck.Headers.IfNoneMatch.Add(pngTag);
        using var jpegResponse = await student.SendAsync(staleCheck);
        Assert.Equal(HttpStatusCode.OK, jpegResponse.StatusCode);
        Assert.Equal("image/jpeg", jpegResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(jpegBytes, await jpegResponse.Content.ReadAsByteArrayAsync());

        await UploadAsync(student, "/Profile", "/Profile/Photo", webpBytes, "image/webp", "avatar.webp");
        using var webpResponse = await student.GetAsync("/Profile/Photo");
        Assert.Equal("image/webp", webpResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(webpBytes, await webpResponse.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Removing_photo_before_any_upload_succeeds_cleanly()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        using var removeResponse = await student.PostFormAsync(
            "/Profile/Photo",
            new Dictionary<string, string> { ["remove"] = "true" },
            "/Profile"
        );
        Assert.Equal(HttpStatusCode.Redirect, removeResponse.StatusCode);
        var html = await student.GetStringAsync("/Profile");
        Assert.Contains("Photo removed.", html);
        Assert.DoesNotContain("could not be updated", html);
    }

    [Fact]
    public async Task Student_photos_and_organization_logos_are_isolated_across_accounts()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var studentA = factory.CreateNoRedirectClient();
        using var studentB = factory.CreateNoRedirectClient();
        using var orgA = factory.CreateNoRedirectClient();
        using var orgB = factory.CreateNoRedirectClient();

        await studentA.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        await studentB.PostFormAsync(
            "/Auth/Register",
            new Dictionary<string, string>
            {
                ["FullName"] = "Second Student",
                ["Email"] = "second.student@iskolarngbayan.pup.edu.ph",
                ["Password"] = "StudentPass!234",
                ["ConfirmPassword"] = "StudentPass!234",
                ["AcceptTerms"] = "true",
            },
            "/Auth/Register"
        );

        await UploadAsync(studentA, "/Profile", "/Profile/Photo", Picture);
        Assert.Equal(HttpStatusCode.NotFound, (await studentB.GetAsync("/Profile/Photo")).StatusCode);

        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01 };
        await UploadAsync(studentB, "/Profile", "/Profile/Photo", jpegBytes, "image/jpeg", "b.jpg");
        Assert.Equal(Picture, await studentA.GetByteArrayAsync("/Profile/Photo"));
        Assert.Equal(jpegBytes, await studentB.GetByteArrayAsync("/Profile/Photo"));

        await studentB.PostFormAsync(
            "/Profile/Photo",
            new Dictionary<string, string> { ["remove"] = "true" },
            "/Profile"
        );
        Assert.Equal(HttpStatusCode.NotFound, (await studentB.GetAsync("/Profile/Photo")).StatusCode);
        Assert.Equal(Picture, await studentA.GetByteArrayAsync("/Profile/Photo"));

        // Two-organization logo isolation
        int gdgId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            gdgId = await db.Organizations.Where(o => o.ShortCode == "GDG").Select(o => o.OrganizationId).SingleAsync();
        }
        await orgB.PostFormAsync(
            "/Auth/Register",
            new Dictionary<string, string>
            {
                ["FullName"] = "GDG Organizer",
                ["Email"] = "gdg.org@iskolarngbayan.pup.edu.ph",
                ["Password"] = "OrgPass!234",
                ["ConfirmPassword"] = "OrgPass!234",
                ["AcceptTerms"] = "true",
            },
            "/Auth/Register"
        );
        using (var admin = factory.CreateNoRedirectClient())
        {
            await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var gdgUserId = await db
                .Users.Where(u => u.Email == "gdg.org@iskolarngbayan.pup.edu.ph")
                .Select(u => u.Id)
                .SingleAsync();
            await admin.PostFormAsync(
                "/Admin/Users/SetRole",
                new Dictionary<string, string>
                {
                    ["userId"] = gdgUserId.ToString(CultureInfo.InvariantCulture),
                    ["role"] = "Organization",
                    ["organizationId"] = gdgId.ToString(CultureInfo.InvariantCulture),
                },
                "/Admin/Users"
            );
        }
        using var orgBClient = factory.CreateNoRedirectClient();
        await orgBClient.LoginAsync("gdg.org@iskolarngbayan.pup.edu.ph", "OrgPass!234");
        await orgA.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        await UploadAsync(orgA, "/Organizations/Profile", "/Organizations/Logo", Picture);
        Assert.Equal(HttpStatusCode.NotFound, (await orgBClient.GetAsync("/Organizations/Logo")).StatusCode);
        await UploadAsync(
            orgBClient,
            "/Organizations/Profile",
            "/Organizations/Logo",
            jpegBytes,
            "image/jpeg",
            "gdg.jpg"
        );
        Assert.Equal(Picture, await orgA.GetByteArrayAsync("/Organizations/Logo"));
        Assert.Equal(jpegBytes, await orgBClient.GetByteArrayAsync("/Organizations/Logo"));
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
        using var otherStudent = factory.CreateNoRedirectClient();

        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        await otherStudent.PostFormAsync(
            "/Auth/Register",
            new Dictionary<string, string>
            {
                ["FullName"] = "Other Rate Student",
                ["Email"] = "other.rate@iskolarngbayan.pup.edu.ph",
                ["Password"] = "StudentPass!234",
                ["ConfirmPassword"] = "StudentPass!234",
                ["AcceptTerms"] = "true",
            },
            "/Auth/Register"
        );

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

        // Another signed-in student is not affected by the first student's quota.
        await UploadAsync(otherStudent, "/Profile", "/Profile/Photo", Picture);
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

    private static async Task UploadAsync(
        HttpClient client,
        string page,
        string path,
        byte[] bytes,
        string contentType = "image/png",
        string fileName = "sample.png"
    )
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(await client.GetAntiforgeryTokenAsync(page)), "__RequestVerificationToken");
        content.Add(new StringContent("99999"), "OrganizationId");
        var image = new ByteArrayContent(bytes);
        image.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        content.Add(image, "image", fileName);
        using var response = await client.PostAsync(path, content);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }
}
