using System.Collections.Concurrent;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Caching.Memory;

namespace CCIScovery.Web.Helpers;

/// <summary>
/// Optional Azure Blob Storage backing store for runtime image uploads (posters, organization logos, student photos).
/// When <c>Uploads:BlobConnectionString</c> is unset, <see cref="IsEnabled"/> is <c>false</c> and callers fall back to
/// local disk so offline LocalDB development and tests work with zero cloud dependency.
/// Includes a bounded in-memory cache and a one-time <c>profiles/</c> index warm-up to stay well inside the
/// Azure for Students Blob Storage free tier (5 GB LRS Hot, 20,000 reads/month, 10,000 writes/month).
/// </summary>
public sealed partial class BlobUploadStore : IDisposable
{
    public const string ConnectionStringConfigurationKey = "Uploads:BlobConnectionString";
    public const string ContainerConfigurationKey = "Uploads:BlobContainer";
    public const string DefaultContainerName = "uploads";
    public const string PostersPrefix = "posters/";
    public const string ProfilesPrefix = "profiles/";

    private const long CacheSizeLimitBytes = 48 * 1024 * 1024;
    private static readonly TimeSpan CacheSlidingExpiration = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ProfileIndexRetryCooldown = TimeSpan.FromSeconds(60);

    private readonly BlobContainerClient? _container;
    private readonly ILogger<BlobUploadStore> _logger;
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = CacheSizeLimitBytes });
    private readonly SemaphoreSlim _containerLock = new(1, 1);
    private readonly Lock _profileIndexLock = new();
    private readonly ConcurrentDictionary<string, bool> _profileExists = new(StringComparer.Ordinal);

    private volatile bool _containerEnsured;
    private volatile bool _profileIndexLoaded;
    private long _nextProfileIndexRetryTicks;

    public BlobUploadStore(IConfiguration configuration, ILogger<BlobUploadStore> logger)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(logger);

        _logger = logger;
        ContainerName = NormalizeContainerName(configuration[ContainerConfigurationKey]);

        var connectionString = configuration[ConnectionStringConfigurationKey]?.Trim();
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            try
            {
                _container = new BlobContainerClient(connectionString, ContainerName);
                LogBlobStorageEnabled(_logger, ContainerName);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException)
            {
                LogBlobConnectionStringInvalid(_logger, ex);
            }
        }
    }

    public bool IsEnabled => _container is not null;

    public string ContainerName { get; }

    public static string NormalizeContainerName(string? configured)
    {
        var trimmed = configured?.Trim().ToLowerInvariant();
        return string.IsNullOrWhiteSpace(trimmed) ? DefaultContainerName : trimmed;
    }

    public async Task UploadAsync(
        string blobName,
        ReadOnlyMemory<byte> data,
        string contentType,
        string? cacheControl,
        CancellationToken cancellationToken
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blobName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

        var container = RequireContainer();
        await EnsureContainerExistsAsync(container, cancellationToken);

        var client = container.GetBlobClient(blobName);
        var options = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType, CacheControl = cacheControl },
        };

        var response = await client.UploadAsync(BinaryData.FromBytes(data), options, cancellationToken);
        var rawTicks = response.Value.LastModified.UtcTicks;
        var bytes = data.ToArray();

        CacheBlob(blobName, new BlobObject(bytes, contentType, rawTicks));
        if (blobName.StartsWith(ProfilesPrefix, StringComparison.Ordinal))
        {
            _profileExists[blobName] = true;
        }
    }

    public async Task<BlobObject?> DownloadAsync(string blobName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blobName);

        if (_cache.TryGetValue(blobName, out BlobObject? cached))
        {
            return cached;
        }

        var container = RequireContainer();
        try
        {
            var response = await container.GetBlobClient(blobName).DownloadContentAsync(cancellationToken);
            var bytes = response.Value.Content.ToArray();
            if (bytes.Length is <= 0 or > (int)PosterStorage.MaxBytes)
            {
                return null;
            }

            var detectedType = PosterStorage.DetectContentType(bytes);
            if (detectedType is null)
            {
                return null;
            }

            var item = new BlobObject(bytes, detectedType, response.Value.Details.LastModified.UtcTicks);
            CacheBlob(blobName, item);
            if (blobName.StartsWith(ProfilesPrefix, StringComparison.Ordinal))
            {
                _profileExists[blobName] = true;
            }

            return item;
        }
        catch (RequestFailedException ex) when (IsNotFound(ex))
        {
            if (blobName.StartsWith(ProfilesPrefix, StringComparison.Ordinal))
            {
                _profileExists[blobName] = false;
            }

            return null;
        }
        catch (RequestFailedException ex)
        {
            LogBlobDownloadFailed(_logger, blobName, ex.Status, ex);
            return null;
        }
    }

    public async Task<bool> TryDeleteAsync(string blobName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blobName);

        _cache.Remove(blobName);
        if (blobName.StartsWith(ProfilesPrefix, StringComparison.Ordinal))
        {
            _profileExists[blobName] = false;
        }

        var container = RequireContainer();
        try
        {
            var response = await container
                .GetBlobClient(blobName)
                .DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots, cancellationToken: cancellationToken);
            return response.Value;
        }
        catch (RequestFailedException ex) when (IsNotFound(ex))
        {
            return false;
        }
        catch (RequestFailedException ex)
        {
            LogBlobDeleteFailed(_logger, blobName, ex.Status, ex);
            return false;
        }
    }

    public bool ProfileBlobExists(string blobName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blobName);

        if (_container is null)
        {
            return false;
        }

        if (_profileExists.TryGetValue(blobName, out var known))
        {
            return known;
        }

        EnsureProfileIndexLoaded(_container);
        return _profileExists.TryGetValue(blobName, out known) && known;
    }

    public void Dispose()
    {
        _cache.Dispose();
        _containerLock.Dispose();
    }

    private BlobContainerClient RequireContainer() =>
        _container ?? throw new InvalidOperationException("Azure Blob Storage is not configured.");

    private async Task EnsureContainerExistsAsync(BlobContainerClient container, CancellationToken cancellationToken)
    {
        if (_containerEnsured)
        {
            return;
        }

        await _containerLock.WaitAsync(cancellationToken);
        try
        {
            if (_containerEnsured)
            {
                return;
            }

            await container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
            _containerEnsured = true;
        }
        finally
        {
            _containerLock.Release();
        }
    }

    private void EnsureProfileIndexLoaded(BlobContainerClient container)
    {
        if (_profileIndexLoaded)
        {
            return;
        }

        var nowTicks = DateTimeOffset.UtcNow.UtcTicks;
        if (Volatile.Read(ref _nextProfileIndexRetryTicks) > nowTicks)
        {
            return;
        }

        lock (_profileIndexLock)
        {
            if (_profileIndexLoaded || Volatile.Read(ref _nextProfileIndexRetryTicks) > nowTicks)
            {
                return;
            }

            try
            {
                foreach (
                    var blob in container.GetBlobs(
                        new GetBlobsOptions { Prefix = ProfilesPrefix },
                        CancellationToken.None
                    )
                )
                {
                    _profileExists.TryAdd(blob.Name, true);
                }

                _profileIndexLoaded = true;
            }
            catch (RequestFailedException ex) when (IsNotFound(ex))
            {
                // Container does not exist yet; nothing has been uploaded.
                _profileIndexLoaded = true;
            }
            catch (RequestFailedException ex)
            {
                Volatile.Write(ref _nextProfileIndexRetryTicks, nowTicks + ProfileIndexRetryCooldown.Ticks);
                LogProfileIndexWarmupFailed(_logger, ex.Status, ex);
            }
        }
    }

    private void CacheBlob(string blobName, BlobObject item)
    {
        if (item.Bytes.Length > CacheSizeLimitBytes)
        {
            return;
        }

        using var entry = _cache.CreateEntry(blobName);
        entry.Size = item.Bytes.Length;
        entry.SlidingExpiration = CacheSlidingExpiration;
        entry.Value = item;
    }

    private static bool IsNotFound(RequestFailedException ex) =>
        ex.Status == StatusCodes.Status404NotFound
        || string.Equals(ex.ErrorCode, BlobErrorCode.BlobNotFound.ToString(), StringComparison.Ordinal)
        || string.Equals(ex.ErrorCode, BlobErrorCode.ContainerNotFound.ToString(), StringComparison.Ordinal);

    public sealed record BlobObject(byte[] Bytes, string ContentType, long RawLastWriteUtcTicks);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Azure Blob Storage enabled for runtime uploads in private container '{ContainerName}'."
    )]
    private static partial void LogBlobStorageEnabled(ILogger logger, string containerName);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Uploads:BlobConnectionString is malformed; falling back to local disk storage instead of crashing startup."
    )]
    private static partial void LogBlobConnectionStringInvalid(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not download blob '{BlobName}' (HTTP {StatusCode}).")]
    private static partial void LogBlobDownloadFailed(ILogger logger, string blobName, int statusCode, Exception ex);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete blob '{BlobName}' (HTTP {StatusCode}).")]
    private static partial void LogBlobDeleteFailed(ILogger logger, string blobName, int statusCode, Exception ex);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Profile image index warmup from Azure Blob Storage failed (HTTP {StatusCode}); falling back to monograms temporarily."
    )]
    private static partial void LogProfileIndexWarmupFailed(ILogger logger, int statusCode, Exception ex);
}
