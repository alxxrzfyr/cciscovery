using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed class ProfileTests
{
    private static readonly byte[] Picture = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="
    );

    [TestCase("/")]
    [TestCase("/Events")]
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
        Assert.That(studentHtml, Does.Contain("/Logo"));

        var html = await visitor.GetStringAsync(url);
        Assert.That(html, Does.Contain("cci-board-card"));
        Assert.That(html, Does.Contain("cci-board-details"));
        Assert.That(html, Does.Contain("/Events/Details/"));
        Assert.That(html, Does.Contain("/Logo"));
        Assert.That(html, Does.Not.Contain("cci-sheet-row"));
        Assert.That(html, Does.Not.Contain("/Bookmarks/Toggle"));
        Assert.That(html, Does.Not.Contain("/Registrations/Create"));
        Assert.That(html, Does.Not.Contain("/Profile/Logos/"));
        Assert.That(html, Does.Not.Contain(DemoDataSeeder.PendingEventTitle));
    }

    [Test]
    public async Task Student_board_links_to_details_and_profile_updates_only_personal_fields()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var html = await student.GetStringAsync("/Events");
        Assert.That(html, Does.Contain("cci-board-card"));
        Assert.That(html, Does.Contain("/Events/Details/"));
        Assert.That(html, Does.Not.Contain(DemoDataSeeder.PendingEventTitle));
        Assert.That(html, Does.Contain("/Bookmarks/Toggle"));
        Assert.That(html, Does.Contain("/Registrations/Create"));
        Assert.That(html, Does.Contain("/Profile"));

        var fields = new Dictionary<string, string>
        {
            ["FullName"] = "  Updated Student  ",
            ["ProgramCode"] = " BSIT ",
            ["StudentId"] = "99999",
            ["Email"] = DemoDataSeeder.AdminEmail,
            ["OrganizationId"] = "1",
        };
        var response = await student.PostFormAsync("/Profile", fields, "/Profile");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var profileHtml = await student.GetStringAsync("/Profile");
        Assert.That(profileHtml, Does.Contain("Updated Student"));
        Assert.That(profileHtml, Does.Contain("Student profile updated."));

        fields["FullName"] = new string('A', 121);
        using var overLengthResponse = await student.PostFormAsync("/Profile", fields, "/Profile");
        Assert.That(overLengthResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        fields["FullName"] = " ";
        response = await student.PostFormAsync("/Profile", fields, "/Profile");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.StudentEmail);
        Assert.That(account.FullName, Is.EqualTo("Updated Student"));
        Assert.That(account.ProgramCode, Is.EqualTo("BSIT"));
        Assert.That(account.OrganizationId, Is.Null);
    }

    [Test]
    public async Task Photo_is_private_and_invalid_upload_keeps_existing_image()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        const string path = "/Profile/Photo";
        Assert.That((await student.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        await UploadAsync(student, "/Profile", path, Picture);
        await UploadAsync(student, "/Profile", path, "incorrect signature"u8.ToArray());
        var photo = await student.GetAsync(path);
        Assert.That(photo.Headers.CacheControl?.NoStore ?? false, Is.False);
        Assert.That(photo.Headers.CacheControl?.Private, Is.True);
        Assert.That(await photo.Content.ReadAsByteArrayAsync(), Is.EqualTo(Picture));
        Assert.That(await student.GetStringAsync("/Profile"), Does.Contain("Remove photo"));
        await student.PostFormAsync(path, new Dictionary<string, string> { ["remove"] = "true" }, "/Profile");
        Assert.That((await student.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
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
        Assert.That(await organizer.GetByteArrayAsync("/Organizations/Logo"), Is.EqualTo(Picture));
        Assert.That(await student.GetByteArrayAsync(url), Is.EqualTo(Picture));
        Assert.That(await student.GetByteArrayAsync(publicLogoUrl), Is.EqualTo(Picture));
        Assert.That(await student.GetStringAsync("/Events"), Does.Contain(publicLogoUrl));
        await organizer.PostFormAsync(
            "/Organizations/Logo",
            new Dictionary<string, string> { ["remove"] = "true" },
            "/Organizations/Profile"
        );
        Assert.That((await student.GetAsync(url)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await student.GetAsync(publicLogoUrl)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Profiles_enforce_roles_and_antiforgery()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var organizer = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        Assert.That(
            (await organizer.GetAsync("/Profile")).Headers.Location!.OriginalString,
            Does.Contain("/Auth/AccessDenied")
        );
        Assert.That(
            (await organizer.GetAsync("/Profile/Photo")).Headers.Location!.OriginalString,
            Does.Contain("/Auth/AccessDenied")
        );
        Assert.That(
            (await student.GetAsync("/Organizations/Logo")).Headers.Location!.OriginalString,
            Does.Contain("/Auth/AccessDenied")
        );
        Assert.That((await student.PostAsync("/Profile", null)).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(
            (await student.PostAsync("/Profile/Photo", null)).StatusCode,
            Is.EqualTo(HttpStatusCode.BadRequest)
        );
        Assert.That(
            (await organizer.PostAsync("/Organizations/Logo", null)).StatusCode,
            Is.EqualTo(HttpStatusCode.BadRequest)
        );
    }

    [Test]
    public async Task Photo_is_revalidated_with_an_etag_instead_of_downloaded_on_every_view()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        await UploadAsync(student, "/Profile", "/Profile/Photo", Picture);

        using var first = await student.GetAsync("/Profile/Photo");
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(first.Headers.CacheControl?.NoStore ?? false, Is.False);
        Assert.That(first.Headers.CacheControl?.Private, Is.True);
        Assert.That(first.Headers.CacheControl?.NoCache, Is.True);
        Assert.That(first.Headers.CacheControl?.MustRevalidate, Is.True);
        Assert.That(first.Headers.Vary, Does.Contain("Cookie"));
        Assert.That(first.Headers.ETag, Is.Not.Null);
        Assert.That(first.Content.Headers.LastModified, Is.Not.Null);

        using var conditional = new HttpRequestMessage(HttpMethod.Get, "/Profile/Photo");
        conditional.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        using var second = await student.SendAsync(conditional);
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.NotModified));

        // The page itself is never cached; only the image revalidates.
        using var page = await student.GetAsync("/Profile");
        Assert.That(page.Headers.CacheControl?.NoStore, Is.True);
    }

    [Test]
    public async Task Replacing_image_across_formats_updates_content_type_and_invalidates_old_etag()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01 };
        var webpBytes = "RIFF\x12\x00\x00\x00WEBP"u8.ToArray();

        await UploadAsync(student, "/Profile", "/Profile/Photo", Picture, "image/png", "avatar.png");
        using var pngResponse = await student.GetAsync("/Profile/Photo");
        Assert.That(pngResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("image/png"));
        var pngTag = pngResponse.Headers.ETag!;

        await UploadAsync(student, "/Profile", "/Profile/Photo", jpegBytes, "image/jpeg", "avatar.jpg");
        using var staleCheck = new HttpRequestMessage(HttpMethod.Get, "/Profile/Photo");
        staleCheck.Headers.IfNoneMatch.Add(pngTag);
        using var jpegResponse = await student.SendAsync(staleCheck);
        Assert.That(jpegResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(jpegResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("image/jpeg"));
        Assert.That(await jpegResponse.Content.ReadAsByteArrayAsync(), Is.EqualTo(jpegBytes));

        await UploadAsync(student, "/Profile", "/Profile/Photo", webpBytes, "image/webp", "avatar.webp");
        using var webpResponse = await student.GetAsync("/Profile/Photo");
        Assert.That(webpResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("image/webp"));
        Assert.That(await webpResponse.Content.ReadAsByteArrayAsync(), Is.EqualTo(webpBytes));
    }

    [Test]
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
        Assert.That(removeResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var html = await student.GetStringAsync("/Profile");
        Assert.That(html, Does.Contain("Photo removed."));
        Assert.That(html, Does.Not.Contain("could not be updated"));
    }

    [Test]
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
        Assert.That((await studentB.GetAsync("/Profile/Photo")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01 };
        await UploadAsync(studentB, "/Profile", "/Profile/Photo", jpegBytes, "image/jpeg", "b.jpg");
        Assert.That(await studentA.GetByteArrayAsync("/Profile/Photo"), Is.EqualTo(Picture));
        Assert.That(await studentB.GetByteArrayAsync("/Profile/Photo"), Is.EqualTo(jpegBytes));

        await studentB.PostFormAsync(
            "/Profile/Photo",
            new Dictionary<string, string> { ["remove"] = "true" },
            "/Profile"
        );
        Assert.That((await studentB.GetAsync("/Profile/Photo")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await studentA.GetByteArrayAsync("/Profile/Photo"), Is.EqualTo(Picture));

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
        Assert.That((await orgBClient.GetAsync("/Organizations/Logo")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        await UploadAsync(
            orgBClient,
            "/Organizations/Profile",
            "/Organizations/Logo",
            jpegBytes,
            "image/jpeg",
            "gdg.jpg"
        );
        Assert.That(await orgA.GetByteArrayAsync("/Organizations/Logo"), Is.EqualTo(Picture));
        Assert.That(await orgBClient.GetByteArrayAsync("/Organizations/Logo"), Is.EqualTo(jpegBytes));
    }

    [Test]
    public async Task Photo_can_be_replaced_and_removed_while_a_previous_read_has_finished()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await UploadAsync(student, "/Profile", "/Profile/Photo", Picture);
            Assert.That(await student.GetByteArrayAsync("/Profile/Photo"), Is.EqualTo(Picture));
        }
        await student.PostFormAsync(
            "/Profile/Photo",
            new Dictionary<string, string> { ["remove"] = "true" },
            "/Profile"
        );
        Assert.That((await student.GetAsync("/Profile/Photo")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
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
        Assert.That(limited.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(limited.Headers.Contains("Retry-After"), Is.True);

        // Another signed-in student is not affected by the first student's quota.
        await UploadAsync(otherStudent, "/Profile", "/Profile/Photo", Picture);
    }

    [Test]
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
        Assert.That(
            (await student.PostFormAsync("/Profile", fields, "/Profile")).StatusCode,
            Is.EqualTo(HttpStatusCode.Redirect)
        );
        await AssertStoredAsync(factory, "2022-00001", "BSIT");

        fields["StudentNumber"] = "   ";
        fields["ProgramCode"] = "\t ";
        Assert.That(
            (await student.PostFormAsync("/Profile", fields, "/Profile")).StatusCode,
            Is.EqualTo(HttpStatusCode.Redirect)
        );
        await AssertStoredAsync(factory, null, null);
    }

    [TestCase(true, "/Profile")]
    [TestCase(false, "/Organizations/Profile")]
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

        Assert.That(html, Does.Not.Match(@"\sstyle\s*=").IgnoreCase);
        Assert.That(html, Does.Not.Contain("<style").IgnoreCase);
    }

    [Test]
    public async Task Student_profile_renders_in_the_student_area_and_app_shell()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        var html = await student.GetStringAsync("/Profile");

        Assert.That(html, Does.Contain("cci-area-student"));
        Assert.That(html, Does.Contain("cci-shell-app"));
        Assert.That(html, Does.Not.Contain("cci-area-public"));
        Assert.That(html, Does.Not.Contain("cci-public-header"));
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
        Assert.That(account.StudentNumber, Is.EqualTo(studentNumber));
        Assert.That(account.ProgramCode, Is.EqualTo(programCode));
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
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
    }
}
