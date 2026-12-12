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

public sealed class PosterUploadTests
{
    private const string CreateUrl = "/Organizations/Events/Create";

    public static TheoryData<string, string, string> ValidPosters =>
        new()
        {
            { "launch-night.png", "image/png", ".png" },
            { "launch-night.JPEG", "image/jpeg", ".jpg" },
            { "launch-night.webp", "image/webp", ".webp" },
        };

    public static TheoryData<string, string, string, string> InvalidPosters =>
        new()
        {
            {
                "poster.svg",
                "image/svg+xml",
                "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>",
                PosterStorage.InvalidTypeMessage
            },
            { "notes.txt", "text/plain", "just some text, not an image", PosterStorage.InvalidTypeMessage },
            { "poster.gif", "image/gif", "GIF89a fake gif payload", PosterStorage.InvalidTypeMessage },
            { "spoofed.png", "image/png", "MZ this is really an executable", PosterStorage.SignatureMismatchMessage },
            { "spoofed.webp", "image/webp", "RIFF0000AVI not a webp file", PosterStorage.SignatureMismatchMessage },
        };

    [Theory]
    [MemberData(nameof(ValidPosters))]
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
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Organizations/Manage", response.Headers.Location!.OriginalString);

        int eventId;
        string posterPath;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.Title == "Poster Upload Showcase");
            Assert.NotNull(evt.PosterPath);
            posterPath = evt.PosterPath!;
            Assert.Matches(
                "^/uploads/posters/[0-9a-f]{32}"
                    + expectedExtension.Replace(".", "\\.", StringComparison.Ordinal)
                    + "$",
                posterPath
            );
            evt.Status = EventStatus.Approved;
            await db.SaveChangesAsync();
            eventId = evt.EventId;
        }

        var storedFile = Path.Combine(factory.PosterDirectory, Path.GetFileName(posterPath));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(storedFile));

        var visitor = factory.CreateNoRedirectClient();
        var detailsHtml = await visitor.GetStringAsync($"/Events/Details/{eventId}");
        Assert.Contains($"src=\"{posterPath}\"", detailsHtml);
        Assert.Contains("cci-poster-photo", detailsHtml);

        var listHtml = await visitor.GetStringAsync("/Events?Search=Poster+Upload+Showcase");
        Assert.Contains($"src=\"{posterPath}\"", listHtml);

        using var image = await visitor.GetAsync(posterPath);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal(contentType, image.Content.Headers.ContentType!.MediaType);
        Assert.Equal(bytes, await image.Content.ReadAsByteArrayAsync());
    }

    [Fact]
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
            Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        }

        var (eventId, firstPath) = await GetPosterAsync(factory, "Poster Lifecycle Draft");
        Assert.NotNull(firstPath);
        Assert.True(File.Exists(StoredPath(factory, firstPath!)));

        var editUrl = $"/Organizations/Events/Edit/{eventId}";
        var editHtml = await client.GetStringAsync(editUrl);
        Assert.Contains("enctype=\"multipart/form-data\"", editHtml);
        Assert.Contains($"data-saved-src=\"{firstPath}\"", editHtml);
        Assert.Contains("Change poster", editHtml);

        // Replace with a WebP poster: the new file is stored and the old one is deleted.
        var webp = PosterBytes("image/webp");
        using (
            var replaced = await PostEventAsync(client, editUrl, fields, ("second.webp", "image/webp", webp), editUrl)
        )
        {
            Assert.Equal(HttpStatusCode.Redirect, replaced.StatusCode);
        }

        var (_, secondPath) = await GetPosterAsync(factory, "Poster Lifecycle Draft");
        Assert.NotNull(secondPath);
        Assert.NotEqual(firstPath, secondPath);
        Assert.EndsWith(".webp", secondPath, StringComparison.Ordinal);
        Assert.False(File.Exists(StoredPath(factory, firstPath!)));
        Assert.Equal(webp, await File.ReadAllBytesAsync(StoredPath(factory, secondPath!)));

        // Saving without a new file keeps the current poster.
        using (var kept = await PostEventAsync(client, editUrl, fields, null, editUrl))
        {
            Assert.Equal(HttpStatusCode.Redirect, kept.StatusCode);
        }

        Assert.Equal(secondPath, (await GetPosterAsync(factory, "Poster Lifecycle Draft")).PosterPath);
        Assert.True(File.Exists(StoredPath(factory, secondPath!)));

        // RemovePoster returns the event to its generated artwork and deletes the file.
        var removeFields = new Dictionary<string, string>(fields) { ["RemovePoster"] = "true" };
        using (var removed = await PostEventAsync(client, editUrl, removeFields, null, editUrl))
        {
            Assert.Equal(HttpStatusCode.Redirect, removed.StatusCode);
        }

        Assert.Null((await GetPosterAsync(factory, "Poster Lifecycle Draft")).PosterPath);
        Assert.False(File.Exists(StoredPath(factory, secondPath!)));
        Assert.Empty(Directory.EnumerateFiles(factory.PosterDirectory));

        var afterRemoveHtml = await client.GetStringAsync(editUrl);
        Assert.DoesNotContain("/uploads/posters/", afterRemoveHtml);
        Assert.Contains("Upload poster", afterRemoveHtml);
    }

    [Theory]
    [MemberData(nameof(InvalidPosters))]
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

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(expectedError, html);
        await AssertNothingStoredAsync(factory, "Rejected Poster Draft");
    }

    [Fact]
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
            Assert.Equal(HttpStatusCode.OK, mismatched.StatusCode);
            Assert.Contains(PosterStorage.InvalidTypeMessage, await mismatched.Content.ReadAsStringAsync());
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
            Assert.Equal(HttpStatusCode.OK, tooLarge.StatusCode);
            Assert.Contains(PosterStorage.TooLargeMessage, await tooLarge.Content.ReadAsStringAsync());
        }

        await AssertNothingStoredAsync(factory, "Rejected Poster Draft");
    }

    [Theory]
    [InlineData("/uploads/posters/../../appsettings.json")]
    [InlineData("/uploads/posters/0123456789abcdef0123456789abcdef.svg")]
    [InlineData("/uploads/posters/..%2F0123456789abcdef0123456789abcdef.png")]
    [InlineData("https://evil.example.com/uploads/posters/0123456789abcdef0123456789abcdef.png")]
    [InlineData("/css/site.css")]
    [InlineData("")]
    public void Poster_paths_outside_the_managed_upload_folder_are_never_treated_as_posters(string path)
    {
        Assert.False(PosterStorage.IsManagedPath(path));
    }

    [Fact]
    public void Generated_poster_paths_are_recognized()
    {
        Assert.True(PosterStorage.IsManagedPath("/uploads/posters/0123456789abcdef0123456789abcdef.png"));
        Assert.True(PosterStorage.IsManagedPath("/uploads/posters/0123456789abcdef0123456789abcdef.jpg"));
        Assert.True(PosterStorage.IsManagedPath("/uploads/posters/0123456789abcdef0123456789abcdef.webp"));
    }

    private static async Task AssertNothingStoredAsync(CCIScoveryWebApplicationFactory factory, string title)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Events.AnyAsync(e => e.Title == title));
        Assert.True(
            !Directory.Exists(factory.PosterDirectory) || !Directory.EnumerateFiles(factory.PosterDirectory).Any()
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
