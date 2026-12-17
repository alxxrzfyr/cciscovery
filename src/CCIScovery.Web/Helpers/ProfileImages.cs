using System.Collections.Concurrent;
using System.Globalization;
using Azure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace CCIScovery.Web.Helpers;

/// <summary>Keep profile images outside the static web root (Azure Blob Storage in cloud, local App_Data offline). Only server-resolved IDs can name files.</summary>
public sealed class ProfileImages(
    IWebHostEnvironment environment,
    IConfiguration configuration,
    BlobUploadStore? blobStore = null
)
{
    private const int MaxCachedEntries = 10_000;
    private readonly string directory = ResolveDirectory(environment, configuration);
    private readonly ConcurrentDictionary<string, ImageMeta> metadataCache = new(StringComparer.Ordinal);

    private static string ResolveDirectory(IWebHostEnvironment environment, IConfiguration configuration)
    {
        var configured = configuration["Uploads:ProfileDirectory"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured);
        }

        if (
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBSITE_INSTANCE_ID"))
            && Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } home
        )
        {
            return Path.GetFullPath(Path.Combine(home, "data", "profiles"));
        }

        return Path.GetFullPath(Path.Combine(environment.ContentRootPath, "App_Data", "profiles"));
    }

    public bool UseBlobStorage => blobStore?.IsEnabled == true;

    public ImageFile Student(int id)
    {
        var key = "student-" + id.ToString(CultureInfo.InvariantCulture);
        return new(key, Path.Combine(directory, key + ".image"), metadataCache, blobStore);
    }

    public ImageFile Organization(int id)
    {
        var key = "org-" + id.ToString(CultureInfo.InvariantCulture);
        return new(key, Path.Combine(directory, key + ".image"), metadataCache, blobStore);
    }

    public readonly record struct ImageMeta(bool Exists, long Length, long RawLastWriteUtcTicks, string? ContentType)
    {
        public static ImageMeta Missing => new(false, 0, 0, null);
    }

    public sealed class ImageFile(
        string key,
        string path,
        ConcurrentDictionary<string, ImageMeta> cache,
        BlobUploadStore? blobStore
    )
    {
        private string BlobName => string.Concat(BlobUploadStore.ProfilesPrefix, key, ".image");

        public bool Exists
        {
            get
            {
                if (blobStore?.IsEnabled == true)
                {
                    return blobStore.ProfileBlobExists(BlobName);
                }

                if (cache.TryGetValue(key, out var cached))
                {
                    return cached.Exists;
                }

                var exists = File.Exists(path);
                if (!exists)
                {
                    SetCache(ImageMeta.Missing);
                }

                return exists;
            }
        }

        /// <summary>
        /// Evaluates conditional request headers from cached or handle-bound metadata before allocating any full-file
        /// buffer, then reads the image fully into memory so no file handle outlives this call.
        /// </summary>
        public async Task<IActionResult> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
        {
            if (blobStore?.IsEnabled == true)
            {
                try
                {
                    var blob = await blobStore.DownloadAsync(BlobName, cancellationToken);
                    if (blob is null)
                    {
                        return new NotFoundResult();
                    }

                    if (IsNotModified(request, blob.Bytes.Length, blob.RawLastWriteUtcTicks))
                    {
                        return CreateNotModifiedResult(request, blob.Bytes.Length, blob.RawLastWriteUtcTicks);
                    }

                    var (blobLastModified, blobEtag) = BuildValidators(
                        key,
                        blob.Bytes.Length,
                        blob.RawLastWriteUtcTicks
                    );
                    return new FileContentResult(blob.Bytes, blob.ContentType)
                    {
                        LastModified = blobLastModified,
                        EntityTag = blobEtag,
                    };
                }
                catch (RequestFailedException)
                {
                    return new NotFoundResult();
                }
            }

            if (cache.TryGetValue(key, out var cached))
            {
                if (!cached.Exists)
                {
                    return new NotFoundResult();
                }

                if (
                    cached.ContentType is not null
                    && IsNotModified(request, cached.Length, cached.RawLastWriteUtcTicks)
                )
                {
                    return CreateNotModifiedResult(request, cached.Length, cached.RawLastWriteUtcTicks);
                }
            }

            try
            {
                byte[] bytes;
                string? type;
                long rawTicks;
                long length;

                await using (
                    var stream = new FileStream(
                        path,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete,
                        4096,
                        true
                    )
                )
                {
                    length = stream.Length;
                    if (length is <= 0 or > PosterStorage.MaxBytes)
                    {
                        SetCache(ImageMeta.Missing);
                        return new NotFoundResult();
                    }

                    rawTicks = File.GetLastWriteTimeUtc(stream.SafeFileHandle).Ticks;
                    var header = new byte[12];
                    var headerRead = await stream.ReadAtLeastAsync(
                        header,
                        header.Length,
                        throwOnEndOfStream: false,
                        cancellationToken
                    );
                    type = PosterStorage.DetectContentType(header.AsSpan(0, headerRead));
                    if (type is null)
                    {
                        SetCache(ImageMeta.Missing);
                        return new NotFoundResult();
                    }

                    SetCache(new ImageMeta(true, length, rawTicks, type));

                    if (IsNotModified(request, length, rawTicks))
                    {
                        return CreateNotModifiedResult(request, length, rawTicks);
                    }

                    bytes = new byte[length];
                    header.AsSpan(0, headerRead).CopyTo(bytes);
                    if (headerRead < length)
                    {
                        await stream.ReadExactlyAsync(bytes.AsMemory(headerRead), cancellationToken);
                    }
                }

                var (lastModified, etag) = BuildValidators(key, length, rawTicks);
                return new FileContentResult(bytes, type) { LastModified = lastModified, EntityTag = etag };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException)
            {
                SetCache(ImageMeta.Missing);
                return new NotFoundResult();
            }
        }

        public async Task<string?> UpdateAsync(IFormFile? image, bool remove, CancellationToken cancellationToken)
        {
            if (blobStore?.IsEnabled == true)
            {
                try
                {
                    if (remove)
                    {
                        await blobStore.TryDeleteAsync(BlobName, cancellationToken);
                        return null;
                    }

                    if (image is null)
                    {
                        return "Choose a PNG, JPG or WebP image up to 5 MB.";
                    }

                    var validation = await PosterStorage.ValidateAsync(image, cancellationToken);
                    if (!validation.IsValid)
                    {
                        return "Choose a PNG, JPG or WebP image up to 5 MB.";
                    }

                    var contentType = validation.Extension switch
                    {
                        ".png" => "image/png",
                        ".jpg" => "image/jpeg",
                        _ => "image/webp",
                    };

                    using var buffer = new MemoryStream(capacity: (int)Math.Min(image.Length, PosterStorage.MaxBytes));
                    await using (var source = image.OpenReadStream())
                    {
                        await source.CopyToAsync(buffer, cancellationToken);
                    }

                    await blobStore.UploadAsync(
                        BlobName,
                        buffer.GetBuffer().AsMemory(0, (int)buffer.Length),
                        contentType,
                        "private, no-cache, must-revalidate",
                        cancellationToken
                    );
                    return null;
                }
                catch (Exception ex) when (ex is RequestFailedException or IOException)
                {
                    return "Your image could not be updated. Please try again.";
                }
            }

            try
            {
                if (remove)
                {
                    // Reads never keep the file open, so deleting cannot collide with an in-flight response.
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                    SetCache(ImageMeta.Missing);
                    return null;
                }

                if (image is null || !(await PosterStorage.ValidateAsync(image, cancellationToken)).IsValid)
                {
                    return "Choose a PNG, JPG or WebP image up to 5 MB.";
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                // A single atomic replacement also handles changes in file type.
                var temporary = path + "." + Path.GetRandomFileName();
                try
                {
                    await using (
                        var target = new FileStream(
                            temporary,
                            FileMode.CreateNew,
                            FileAccess.Write,
                            FileShare.None,
                            81920,
                            true
                        )
                    )
                    {
                        await image.CopyToAsync(target, cancellationToken);
                    }
                    File.Move(temporary, path, true);
                    cache.TryRemove(key, out _);
                }
                finally
                {
                    if (File.Exists(temporary))
                    {
                        File.Delete(temporary);
                    }
                }
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return "Your image could not be updated. Please try again.";
            }
        }

        private void SetCache(ImageMeta meta)
        {
            if (cache.Count >= MaxCachedEntries && !cache.ContainsKey(key))
            {
                cache.Clear();
            }
            cache[key] = meta;
        }

        private bool IsNotModified(HttpRequest request, long length, long rawTicks)
        {
            var (lastModified, etag) = BuildValidators(key, length, rawTicks);
            var headers = request.GetTypedHeaders();
            if (headers.IfNoneMatch is { Count: > 0 } ifNoneMatch)
            {
                return ifNoneMatch.Any(tag => tag.Equals(EntityTagHeaderValue.Any) || tag.Equals(etag));
            }

            return headers.IfModifiedSince is { } since && lastModified <= since;
        }

        private StatusCodeResult CreateNotModifiedResult(HttpRequest request, long length, long rawTicks)
        {
            var (lastModified, etag) = BuildValidators(key, length, rawTicks);
            var responseHeaders = request.HttpContext.Response.GetTypedHeaders();
            responseHeaders.ETag = etag;
            responseHeaders.LastModified = lastModified;
            return new StatusCodeResult(StatusCodes.Status304NotModified);
        }

        private static (DateTimeOffset LastModified, EntityTagHeaderValue ETag) BuildValidators(
            string key,
            long length,
            long rawTicks
        )
        {
            // Truncate Last-Modified to whole seconds to match HTTP date precision; keep full ticks + key in ETag.
            var modified = new DateTimeOffset(rawTicks - (rawTicks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
            var tag = string.Create(CultureInfo.InvariantCulture, $"\"{key}-{length:x}-{rawTicks:x}\"");
            return (modified, new EntityTagHeaderValue(tag));
        }
    }
}
