using CCIScovery.Web.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace CCIScovery.Tests.Unit;

public sealed class BlobUploadStoreTests
{
    [Fact]
    public void Blob_storage_stays_disabled_when_connection_string_is_missing()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();

        using var store = new BlobUploadStore(config, NullLogger<BlobUploadStore>.Instance);

        Assert.False(store.IsEnabled);
        Assert.Equal(BlobUploadStore.DefaultContainerName, store.ContainerName);
    }

    [Theory]
    [InlineData(null, "uploads")]
    [InlineData("", "uploads")]
    [InlineData("   ", "uploads")]
    [InlineData("  CCIS-Uploads  ", "ccis-uploads")]
    public void Container_name_normalization_falls_back_and_lowercases(string? configured, string expected)
    {
        Assert.Equal(expected, BlobUploadStore.NormalizeContainerName(configured));
    }

    [Fact]
    public void Blob_storage_enables_lazily_when_connection_string_is_configured()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    [BlobUploadStore.ConnectionStringConfigurationKey] = "UseDevelopmentStorage=true",
                    [BlobUploadStore.ContainerConfigurationKey] = "  Uploads-Prod  ",
                }
            )
            .Build();

        using var store = new BlobUploadStore(config, NullLogger<BlobUploadStore>.Instance);
        var env = new StubWebHostEnvironment();
        var posters = new PosterStorage(env, config, store);
        var profiles = new ProfileImages(env, config, store);

        Assert.True(store.IsEnabled);
        Assert.Equal("uploads-prod", store.ContainerName);
        Assert.True(posters.UseBlobStorage);
        Assert.True(profiles.UseBlobStorage);
    }

    [Theory]
    [InlineData("../secret.png")]
    [InlineData("not-a-guid.png")]
    [InlineData("0123456789abcdef0123456789abcdef.svg")]
    public async Task Poster_blob_reads_reject_unmanaged_file_names(string fileName)
    {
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

        var result = await posters.ReadBlobAsync(fileName, CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task Disabled_blob_store_returns_false_for_profile_exists_and_rejects_blob_operations()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();

        using var store = new BlobUploadStore(config, NullLogger<BlobUploadStore>.Instance);

        Assert.False(store.ProfileBlobExists("profiles/org-1.png"));
        Assert.Throws<ArgumentException>(() => store.ProfileBlobExists("   "));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.DownloadAsync("posters/0123456789abcdef0123456789abcdef.png", CancellationToken.None)
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.UploadAsync(
                "posters/0123456789abcdef0123456789abcdef.png",
                new byte[] { 1, 2, 3 },
                "image/png",
                null,
                CancellationToken.None
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.TryDeleteAsync("posters/0123456789abcdef0123456789abcdef.png", CancellationToken.None)
        );
    }

    [Fact]
    public async Task Poster_storage_local_save_and_try_delete_async_clean_up_managed_files_and_ignore_unmanaged()
    {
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

            Assert.False(posters.UseBlobStorage);

            byte[] pngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
            await using var stream = new MemoryStream(pngBytes);
            var formFile = new FormFile(stream, 0, pngBytes.Length, "PosterFile", "banner.png")
            {
                Headers = new HeaderDictionary(),
                ContentType = "image/png",
            };

            var savedPath = await posters.SaveAsync(formFile, ".png", CancellationToken.None);
            Assert.True(PosterStorage.IsManagedPath(savedPath));

            var savedFileName = Path.GetFileName(savedPath);
            var physicalPath = Path.Combine(tempDir, savedFileName);
            Assert.True(File.Exists(physicalPath));

            // ReadBlobAsync returns null when blob storage is disabled, even for valid managed filenames.
            Assert.Null(await posters.ReadBlobAsync(savedFileName, CancellationToken.None));

            // Unmanaged / traversal paths are ignored without deleting anything.
            Assert.False(await posters.TryDeleteAsync(null, CancellationToken.None));
            Assert.False(await posters.TryDeleteAsync("../" + savedFileName, CancellationToken.None));
            Assert.False(await posters.TryDeleteAsync("/uploads/posters/not-a-guid.png", CancellationToken.None));
            Assert.True(File.Exists(physicalPath));

            // Managed path is deleted on first TryDeleteAsync and returns false on subsequent call.
            Assert.True(await posters.TryDeleteAsync(savedPath, CancellationToken.None));
            Assert.False(File.Exists(physicalPath));
            Assert.False(await posters.TryDeleteAsync(savedPath, CancellationToken.None));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void Detect_content_type_identifies_png_jpeg_webp_and_rejects_unknown_headers()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0];
        byte[] webp = [0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50];
        byte[] fakeWebp = [0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x41, 0x56, 0x49, 0x20];
        byte[] shortHeader = [0x89, 0x50];

        Assert.Equal("image/png", PosterStorage.DetectContentType(png));
        Assert.Equal("image/jpeg", PosterStorage.DetectContentType(jpeg));
        Assert.Equal("image/webp", PosterStorage.DetectContentType(webp));
        Assert.Null(PosterStorage.DetectContentType(fakeWebp));
        Assert.Null(PosterStorage.DetectContentType(shortHeader));
        Assert.Null(PosterStorage.DetectContentType(ReadOnlySpan<byte>.Empty));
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
