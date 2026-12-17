using CCIScovery.Web.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace CCIScovery.Tests.Unit;

[TestFixture]
public sealed class BlobUploadStoreTests
{
    [Test]
    public void Blob_storage_stays_disabled_when_connection_string_is_missing()
    {
        // Arrange
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();

        // Act
        using var store = new BlobUploadStore(config, NullLogger<BlobUploadStore>.Instance);

        // Assert
        Assert.That(store.IsEnabled, Is.False);
        Assert.That(store.ContainerName, Is.EqualTo(BlobUploadStore.DefaultContainerName));
    }

    [Test]
    public void Malformed_blob_connection_string_falls_back_cleanly_instead_of_throwing()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    [BlobUploadStore.ConnectionStringConfigurationKey] = "not-a-valid-connection-string",
                }
            )
            .Build();

        // Act
        using var store = new BlobUploadStore(config, NullLogger<BlobUploadStore>.Instance);

        // Assert
        Assert.That(store.IsEnabled, Is.False);
    }

    [Test]
    public void MustBeTrueAttribute_accepts_only_true_boolean_values()
    {
        var attr = new MustBeTrueAttribute();

        Assert.That(attr.IsValid(true), Is.True);
        Assert.That(attr.IsValid(false), Is.False);
        Assert.That(attr.IsValid(null), Is.False);
        Assert.That(attr.IsValid("true"), Is.False);
    }

    [TestCase(null, "uploads")]
    [TestCase("", "uploads")]
    [TestCase("   ", "uploads")]
    [TestCase("  CCIS-Uploads  ", "ccis-uploads")]
    public void Container_name_normalization_falls_back_and_lowercases(string? configured, string expected)
    {
        // Arrange & Act
        var normalized = BlobUploadStore.NormalizeContainerName(configured);

        // Assert
        Assert.That(normalized, Is.EqualTo(expected));
    }

    [Test]
    public void Blob_storage_enables_lazily_when_connection_string_is_configured()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    [BlobUploadStore.ConnectionStringConfigurationKey] = "UseDevelopmentStorage=true",
                    [BlobUploadStore.ContainerConfigurationKey] = "  Uploads-Prod  ",
                }
            )
            .Build();

        // Act
        using var store = new BlobUploadStore(config, NullLogger<BlobUploadStore>.Instance);
        var env = new StubWebHostEnvironment();
        var posters = new PosterStorage(env, config, store);
        var profiles = new ProfileImages(env, config, store);

        // Assert
        Assert.That(store.IsEnabled, Is.True);
        Assert.That(store.ContainerName, Is.EqualTo("uploads-prod"));
        Assert.That(posters.UseBlobStorage, Is.True);
        Assert.That(profiles.UseBlobStorage, Is.True);
    }

    [TestCase("../secret.png")]
    [TestCase("not-a-guid.png")]
    [TestCase("0123456789abcdef0123456789abcdef.svg")]
    public async Task Poster_blob_reads_reject_unmanaged_file_names(string fileName)
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    [BlobUploadStore.ConnectionStringConfigurationKey] = "UseDevelopmentStorage=true",
                }
            )
            .Build();

        using var store = new BlobUploadStore(config, NullLogger<BlobUploadStore>.Instance);
        var posters = new PosterStorage(new StubWebHostEnvironment(), config, store);

        // Act
        var result = await posters.ReadBlobAsync(fileName, CancellationToken.None);

        // Assert
        Assert.That(result, Is.Null);
    }

    [Test]
    public void Disabled_blob_store_returns_false_for_profile_exists_and_rejects_blob_operations()
    {
        // Arrange
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        using var store = new BlobUploadStore(config, NullLogger<BlobUploadStore>.Instance);

        // Act
        var exists = store.ProfileBlobExists("profiles/org-1.png");

        // Assert
        Assert.That(exists, Is.False);
        Assert.Throws<ArgumentException>(() => store.ProfileBlobExists("   "));

        Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.DownloadAsync("posters/0123456789abcdef0123456789abcdef.png", CancellationToken.None)
        );
        Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.UploadAsync(
                "posters/0123456789abcdef0123456789abcdef.png",
                new byte[] { 1, 2, 3 },
                "image/png",
                null,
                CancellationToken.None
            )
        );
        Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.TryDeleteAsync("posters/0123456789abcdef0123456789abcdef.png", CancellationToken.None)
        );
    }

    [Test]
    public async Task Poster_storage_local_save_and_try_delete_async_clean_up_managed_files_and_ignore_unmanaged()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), "cciscovery-poster-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(
                    new Dictionary<string, string?> { [PosterStorage.DirectoryConfigurationKey] = tempDir }
                )
                .Build();

            using var store = new BlobUploadStore(config, NullLogger<BlobUploadStore>.Instance);
            var posters = new PosterStorage(new StubWebHostEnvironment(), config, store);

            Assert.That(posters.UseBlobStorage, Is.False);

            byte[] pngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
            await using var stream = new MemoryStream(pngBytes);
            var formFile = new FormFile(stream, 0, pngBytes.Length, "PosterFile", "banner.png")
            {
                Headers = new HeaderDictionary(),
                ContentType = "image/png",
            };

            // Act
            var savedPath = await posters.SaveAsync(formFile, ".png", CancellationToken.None);
            var savedFileName = Path.GetFileName(savedPath);
            var physicalPath = Path.Combine(tempDir, savedFileName);

            // Assert
            Assert.That(PosterStorage.IsManagedPath(savedPath), Is.True);
            Assert.That(File.Exists(physicalPath), Is.True);

            // ReadBlobAsync returns null when blob storage is disabled, even for valid managed filenames.
            Assert.That(await posters.ReadBlobAsync(savedFileName, CancellationToken.None), Is.Null);

            // Unmanaged / traversal paths are ignored without deleting anything.
            Assert.That(await posters.TryDeleteAsync(null, CancellationToken.None), Is.False);
            Assert.That(await posters.TryDeleteAsync("../" + savedFileName, CancellationToken.None), Is.False);
            Assert.That(
                await posters.TryDeleteAsync("/uploads/posters/not-a-guid.png", CancellationToken.None),
                Is.False
            );
            Assert.That(File.Exists(physicalPath), Is.True);

            // Managed path is deleted on first TryDeleteAsync and returns false on subsequent call.
            Assert.That(await posters.TryDeleteAsync(savedPath, CancellationToken.None), Is.True);
            Assert.That(File.Exists(physicalPath), Is.False);
            Assert.That(await posters.TryDeleteAsync(savedPath, CancellationToken.None), Is.False);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Test]
    public void Detect_content_type_identifies_png_jpeg_webp_and_rejects_unknown_headers()
    {
        // Arrange
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0];
        byte[] webp = [0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50];
        byte[] fakeWebp = [0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x41, 0x56, 0x49, 0x20];
        byte[] shortHeader = [0x89, 0x50];

        // Act
        var pngType = PosterStorage.DetectContentType(png);
        var jpegType = PosterStorage.DetectContentType(jpeg);
        var webpType = PosterStorage.DetectContentType(webp);
        var fakeWebpType = PosterStorage.DetectContentType(fakeWebp);
        var shortHeaderType = PosterStorage.DetectContentType(shortHeader);
        var emptyType = PosterStorage.DetectContentType(ReadOnlySpan<byte>.Empty);

        // Assert
        Assert.That(pngType, Is.EqualTo("image/png"));
        Assert.That(jpegType, Is.EqualTo("image/jpeg"));
        Assert.That(webpType, Is.EqualTo("image/webp"));
        Assert.That(fakeWebpType, Is.Null);
        Assert.That(shortHeaderType, Is.Null);
        Assert.That(emptyType, Is.Null);
    }

    private sealed class StubWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "CCIScovery.Web";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
