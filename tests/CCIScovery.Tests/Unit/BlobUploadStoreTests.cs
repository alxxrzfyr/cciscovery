using CCIScovery.Web.Helpers;
using Microsoft.AspNetCore.Hosting;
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
