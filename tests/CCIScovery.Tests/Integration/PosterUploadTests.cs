using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed class PosterUploadTests
{
    private const string CreateUrl = "/Organizations/Events/Create";

    public static IEnumerable<TestCaseData> ValidPosters
    {
        get
        {
            yield return new TestCaseData("launch-night.png", "image/png", ".png");
            yield return new TestCaseData("launch-night.JPEG", "image/jpeg", ".jpg");
            yield return new TestCaseData("launch-night.webp", "image/webp", ".webp");
        }
    }

    public static IEnumerable<TestCaseData> InvalidPosters
    {
        get
        {
            yield return new TestCaseData(
                "poster.svg",
                "image/svg+xml",
                "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>",
                PosterStorage.InvalidTypeMessage
            );
            yield return new TestCaseData(
                "notes.txt",
                "text/plain",
                "just some text, not an image",
                PosterStorage.InvalidTypeMessage
            );
            yield return new TestCaseData(
                "poster.gif",
                "image/gif",
                "GIF89a fake gif payload",
                PosterStorage.InvalidTypeMessage
            );
            yield return new TestCaseData(
                "spoofed.png",
                "image/png",
                "MZ this is really an executable",
                PosterStorage.SignatureMismatchMessage
            );
            yield return new TestCaseData(
                "spoofed.webp",
                "image/webp",
                "RIFF0000AVI not a webp file",
                PosterStorage.SignatureMismatchMessage
            );
        }
    }

    [TestCaseSource(nameof(ValidPosters))]
    public async Task Organizer_can_create_event_with_png_jpg_or_webp_poster_and_it_renders_everywhere(
        string fileName,
        string contentType,
        string expectedExtension
    )
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var bytes = PosterBytes(contentType);
        using var response = await PostEventAsync(
            client,
            CreateUrl,
            CreateFields("Poster Upload Showcase"),
            (fileName, contentType, bytes),
            CreateUrl
        );
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Organizations/Manage"));

        int eventId;
        string posterPath;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.Title == "Poster Upload Showcase");
            Assert.That(evt.PosterPath, Is.Not.Null);
            posterPath = evt.PosterPath!;
            Assert.That(
                posterPath,
                Does.Match(
                    "^/uploads/posters/[0-9a-f]{32}"
                        + expectedExtension.Replace(".", "\\.", StringComparison.Ordinal)
                        + "$"
                )
            );
            evt.Status = EventStatus.Approved;
            await db.SaveChangesAsync();
            eventId = evt.EventId;
        }

        var storedFile = Path.Combine(factory.PosterDirectory, Path.GetFileName(posterPath));
        Assert.That(await File.ReadAllBytesAsync(storedFile), Is.EqualTo(bytes));

        var visitor = factory.CreateNoRedirectClient();
        var detailsHtml = await visitor.GetStringAsync($"/Events/Details/{eventId}");
        Assert.That(detailsHtml, Does.Contain($"src=\"{posterPath}\""));
        Assert.That(detailsHtml, Does.Contain("cci-poster-photo"));

        var listHtml = await visitor.GetStringAsync("/Events?Search=Poster+Upload+Showcase");
        Assert.That(listHtml, Does.Contain($"src=\"{posterPath}\""));

        using var image = await visitor.GetAsync(posterPath);
        Assert.That(image.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(image.Content.Headers.ContentType!.MediaType, Is.EqualTo(contentType));
        Assert.That(await image.Content.ReadAsByteArrayAsync(), Is.EqualTo(bytes));
    }

    [Test]
    public async Task Organizer_can_replace_keep_and_remove_an_uploaded_poster()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var fields = CreateFields("Poster Lifecycle Draft");
        using (
            var created = await PostEventAsync(
                client,
                CreateUrl,
                fields,
                ("first.png", "image/png", PosterBytes("image/png")),
                CreateUrl
            )
        )
        {
            Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        var (eventId, firstPath) = await GetPosterAsync(factory, "Poster Lifecycle Draft");
        Assert.That(firstPath, Is.Not.Null);
        Assert.That(File.Exists(StoredPath(factory, firstPath!)), Is.True);

        var editUrl = $"/Organizations/Events/Edit/{eventId}";
        var editHtml = await client.GetStringAsync(editUrl);
        Assert.That(editHtml, Does.Contain("enctype=\"multipart/form-data\""));
        Assert.That(editHtml, Does.Contain($"data-saved-src=\"{firstPath}\""));
        Assert.That(editHtml, Does.Contain("Change poster"));

        // Replace with a WebP poster: the new file is stored and the old one is deleted.
        var webp = PosterBytes("image/webp");
        using (
            var replaced = await PostEventAsync(client, editUrl, fields, ("second.webp", "image/webp", webp), editUrl)
        )
        {
            Assert.That(replaced.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        var (_, secondPath) = await GetPosterAsync(factory, "Poster Lifecycle Draft");
        Assert.That(secondPath, Is.Not.Null);
        Assert.That(secondPath, Is.Not.EqualTo(firstPath));
        Assert.That(secondPath, Does.EndWith(".webp"));
        Assert.That(File.Exists(StoredPath(factory, firstPath!)), Is.False);
        Assert.That(await File.ReadAllBytesAsync(StoredPath(factory, secondPath!)), Is.EqualTo(webp));

        // Saving without a new file keeps the current poster.
        using (var kept = await PostEventAsync(client, editUrl, fields, null, editUrl))
        {
            Assert.That(kept.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        Assert.That((await GetPosterAsync(factory, "Poster Lifecycle Draft")).PosterPath, Is.EqualTo(secondPath));
        Assert.That(File.Exists(StoredPath(factory, secondPath!)), Is.True);

        // RemovePoster returns the event to its generated artwork and deletes the file.
        var removeFields = new Dictionary<string, string>(fields) { ["RemovePoster"] = "true" };
        using (var removed = await PostEventAsync(client, editUrl, removeFields, null, editUrl))
        {
            Assert.That(removed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        Assert.That((await GetPosterAsync(factory, "Poster Lifecycle Draft")).PosterPath, Is.Null);
        Assert.That(File.Exists(StoredPath(factory, secondPath!)), Is.False);
        Assert.That(Directory.EnumerateFiles(factory.PosterDirectory), Is.Empty);

        var afterRemoveHtml = await client.GetStringAsync(editUrl);
        Assert.That(afterRemoveHtml, Does.Not.Contain("/uploads/posters/"));
        Assert.That(afterRemoveHtml, Does.Contain("Upload poster"));
    }

    [TestCaseSource(nameof(InvalidPosters))]
    public async Task Create_rejects_unsupported_or_spoofed_poster_files(
        string fileName,
        string contentType,
        string payload,
        string expectedError
    )
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        using var response = await PostEventAsync(
            client,
            CreateUrl,
            CreateFields("Rejected Poster Draft"),
            (fileName, contentType, Encoding.UTF8.GetBytes(payload)),
            CreateUrl
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain(expectedError));
        await AssertNothingStoredAsync(factory, "Rejected Poster Draft");
    }

    [Test]
    public async Task Create_rejects_poster_with_mismatched_content_type_and_oversized_poster()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        using (
            var mismatched = await PostEventAsync(
                client,
                CreateUrl,
                CreateFields("Rejected Poster Draft"),
                ("poster.png", "image/jpeg", PosterBytes("image/png")),
                CreateUrl
            )
        )
        {
            Assert.That(mismatched.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await mismatched.Content.ReadAsStringAsync(), Does.Contain(PosterStorage.InvalidTypeMessage));
        }

        var oversized = new byte[PosterStorage.MaxBytes + 1];
        PosterBytes("image/png").CopyTo(oversized, 0);
        using (
            var tooLarge = await PostEventAsync(
                client,
                CreateUrl,
                CreateFields("Rejected Poster Draft"),
                ("huge.png", "image/png", oversized),
                CreateUrl
            )
        )
        {
            Assert.That(tooLarge.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await tooLarge.Content.ReadAsStringAsync(), Does.Contain(PosterStorage.TooLargeMessage));
        }

        await AssertNothingStoredAsync(factory, "Rejected Poster Draft");
    }

    [TestCase("/uploads/posters/../../appsettings.json")]
    [TestCase("/uploads/posters/0123456789abcdef0123456789abcdef.svg")]
    [TestCase("/uploads/posters/..%2F0123456789abcdef0123456789abcdef.png")]
    [TestCase("https://evil.example.com/uploads/posters/0123456789abcdef0123456789abcdef.png")]
    [TestCase("/css/site.css")]
    [TestCase("")]
    public void Poster_paths_outside_the_managed_upload_folder_are_never_treated_as_posters(string path)
    {
        Assert.That(PosterStorage.IsManagedPath(path), Is.False);
    }

    [Test]
    public void Generated_poster_paths_are_recognized()
    {
        Assert.That(PosterStorage.IsManagedPath("/uploads/posters/0123456789abcdef0123456789abcdef.png"), Is.True);
        Assert.That(PosterStorage.IsManagedPath("/uploads/posters/0123456789abcdef0123456789abcdef.jpg"), Is.True);
        Assert.That(PosterStorage.IsManagedPath("/uploads/posters/0123456789abcdef0123456789abcdef.webp"), Is.True);
    }

    private static async Task AssertNothingStoredAsync(CCIScoveryWebApplicationFactory factory, string title)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(await db.Events.AnyAsync(e => e.Title == title), Is.False);
        Assert.That(
            !Directory.Exists(factory.PosterDirectory) || !Directory.EnumerateFiles(factory.PosterDirectory).Any(),
            Is.True
        );
    }

    private static async Task<(int EventId, string? PosterPath)> GetPosterAsync(
        CCIScoveryWebApplicationFactory factory,
        string title
    )
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db
            .Events.AsNoTracking()
            .Where(e => e.Title == title)
            .Select(e => new { e.EventId, e.PosterPath })
            .SingleAsync();
        return (row.EventId, row.PosterPath);
    }

    private static string StoredPath(CCIScoveryWebApplicationFactory factory, string posterPath) =>
        Path.Combine(factory.PosterDirectory, Path.GetFileName(posterPath));

    private static async Task<HttpResponseMessage> PostEventAsync(
        HttpClient client,
        string url,
        IDictionary<string, string> fields,
        (string FileName, string ContentType, byte[] Bytes)? poster,
        string tokenFromPage
    )
    {
        var token = await client.GetAntiforgeryTokenAsync(tokenFromPage);
        using var content = new MultipartFormDataContent();
        foreach (var (key, value) in fields)
        {
            content.Add(new StringContent(value), key);
        }

        content.Add(new StringContent(token), "__RequestVerificationToken");
        if (poster is { } file)
        {
            var part = new ByteArrayContent(file.Bytes);
            part.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);
            content.Add(part, "PosterFile", file.FileName);
        }

        return await client.PostAsync(url, content);
    }

    private static byte[] PosterBytes(string contentType)
    {
        byte[] header = contentType switch
        {
            "image/png" => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D],
            "image/jpeg" => [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01],
            _ => [.. "RIFF"u8, 0x24, 0x00, 0x00, 0x00, .. "WEBP"u8, .. "VP8 "u8],
        };

        var bytes = new byte[header.Length + 64];
        header.CopyTo(bytes, 0);
        for (var i = header.Length; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(i * 7);
        }

        return bytes;
    }

    private static Dictionary<string, string> CreateFields(string title)
    {
        var start = DateTime.UtcNow.Add(PhilippineTime.Offset).Date.AddDays(21).AddHours(9);
        static string Local(DateTime value) => value.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
        return new()
        {
            ["Title"] = title,
            ["Description"] = "An event used to verify organizer poster uploads end to end.",
            ["Category"] = nameof(EventCategory.Workshop),
            ["EventType"] = nameof(EventType.OnSite),
            ["StartDateLocal"] = Local(start),
            ["EndDateLocal"] = Local(start.AddHours(2)),
            ["RegistrationDeadlineLocal"] = Local(start.AddDays(-1)),
            ["Venue"] = "PUP CCIS Lab 2",
            ["Capacity"] = "40",
        };
    }
}
