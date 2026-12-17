using System.Text.RegularExpressions;

namespace CCIScovery.Web.Helpers;

/// <summary>
/// Validates and stores organizer-uploaded event posters. Only PNG, JPEG and WebP images up to 5 MB are accepted, and
/// each upload must agree on extension, declared content type and file signature (magic bytes). Accepted files are
/// written under <c>wwwroot/uploads/posters</c> with a random GUID name, so user input never reaches the file system path.
/// </summary>
public sealed partial class PosterStorage
{
    /// <summary>Largest poster file accepted (5 MB).</summary>
    public const long MaxBytes = 5 * 1024 * 1024;

    /// <summary>Request body ceiling for the create/edit event forms: the poster plus the remaining form fields.</summary>
    public const long MaxRequestBytes = MaxBytes + (1024 * 1024);

    /// <summary>Public URL prefix that serves stored posters.</summary>
    public const string RequestPath = "/uploads/posters";

    /// <summary>Optional configuration override for the poster directory (used by tests to isolate uploads).</summary>
    public const string DirectoryConfigurationKey = "Uploads:PosterDirectory";

    /// <summary>Value for the file input's <c>accept</c> attribute.</summary>
    public const string AcceptAttribute = ".png,.jpg,.jpeg,.webp,image/png,image/jpeg,image/webp";

    public const string InvalidTypeMessage = "Poster must be a PNG, JPG, or WebP image.";
    public const string TooLargeMessage = "Poster must be 5 MB or smaller.";
    public const string EmptyFileMessage = "The selected poster file is empty.";
    public const string SignatureMismatchMessage =
        "This file is not a valid PNG, JPG, or WebP image. Export the poster again and retry.";

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private readonly BlobUploadStore? _blobStore;

    public PosterStorage(
        IWebHostEnvironment environment,
        IConfiguration configuration,
        BlobUploadStore? blobStore = null
    )
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(configuration);

        _blobStore = blobStore;
        var configured = configuration[DirectoryConfigurationKey];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            DirectoryPath = Path.GetFullPath(configured);
        }
        else if (
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBSITE_INSTANCE_ID"))
            && Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } home
        )
        {
            // Azure App Service Run-From-Package mounts wwwroot read-only; %HOME%/data stays writable across recycles.
            DirectoryPath = Path.GetFullPath(Path.Combine(home, "data", "uploads", "posters"));
        }
        else
        {
            var webRoot = string.IsNullOrWhiteSpace(environment.WebRootPath)
                ? Path.Combine(environment.ContentRootPath, "wwwroot")
                : environment.WebRootPath;
            DirectoryPath = Path.GetFullPath(Path.Combine(webRoot, "uploads", "posters"));
        }
    }

    /// <summary>Absolute directory that holds stored poster files when running on local disk.</summary>
    public string DirectoryPath { get; }

    /// <summary>True when runtime posters are persisted in Azure Blob Storage instead of local disk.</summary>
    public bool UseBlobStorage => _blobStore?.IsEnabled == true;

    /// <summary>True only for paths this class generated: <c>/uploads/posters/&lt;32 hex&gt;.png|jpg|webp</c>.</summary>
    public static bool IsManagedPath(string? posterPath) =>
        !string.IsNullOrEmpty(posterPath) && ManagedPathPattern().IsMatch(posterPath);

    /// <summary>Checks size, extension, declared content type and magic bytes. Returns the canonical extension when valid.</summary>
    public static string? DetectContentType(ReadOnlySpan<byte> header)
    {
        if (MatchesSignature(PosterKind.Png, header))
        {
            return "image/png";
        }

        if (MatchesSignature(PosterKind.Jpeg, header))
        {
            return "image/jpeg";
        }

        if (MatchesSignature(PosterKind.WebP, header))
        {
            return "image/webp";
        }

        return null;
    }

    /// <summary>Checks size, extension, declared content type and magic bytes. Returns the canonical extension when valid.</summary>
    public static async Task<PosterValidationResult> ValidateAsync(IFormFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (file.Length <= 0)
        {
            return PosterValidationResult.Fail(EmptyFileMessage);
        }

        if (file.Length > MaxBytes)
        {
            return PosterValidationResult.Fail(TooLargeMessage);
        }

        var kind = Path.GetExtension(file.FileName ?? string.Empty).ToUpperInvariant() switch
        {
            ".PNG" => PosterKind.Png,
            ".JPG" or ".JPEG" => PosterKind.Jpeg,
            ".WEBP" => PosterKind.WebP,
            _ => PosterKind.None,
        };

        if (kind == PosterKind.None)
        {
            return PosterValidationResult.Fail(InvalidTypeMessage);
        }

        var contentType = (file.ContentType ?? string.Empty).Split(';')[0].Trim();
        var expectedContentType = kind switch
        {
            PosterKind.Png => "image/png",
            PosterKind.Jpeg => "image/jpeg",
            _ => "image/webp",
        };

        if (!string.Equals(contentType, expectedContentType, StringComparison.OrdinalIgnoreCase))
        {
            return PosterValidationResult.Fail(InvalidTypeMessage);
        }

        var header = new byte[12];
        int read;
        await using (var stream = file.OpenReadStream())
        {
            read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        }

        if (!MatchesSignature(kind, header.AsSpan(0, read)))
        {
            return PosterValidationResult.Fail(SignatureMismatchMessage);
        }

        return PosterValidationResult.Ok(
            kind switch
            {
                PosterKind.Png => ".png",
                PosterKind.Jpeg => ".jpg",
                _ => ".webp",
            }
        );
    }

    /// <summary>Writes an already validated poster to Azure Blob Storage (when configured) or local disk and returns its public path.</summary>
    public async Task<string> SaveAsync(IFormFile file, string extension, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        var contentType = extension switch
        {
            ".png" => "image/png",
            ".jpg" => "image/jpeg",
            ".webp" => "image/webp",
            _ => throw new ArgumentException("Unsupported poster extension.", nameof(extension)),
        };

        var fileName = string.Concat(Guid.NewGuid().ToString("N"), extension);

        if (_blobStore?.IsEnabled == true)
        {
            using var buffer = new MemoryStream(capacity: (int)Math.Min(file.Length, MaxBytes));
            await using (var source = file.OpenReadStream())
            {
                await source.CopyToAsync(buffer, cancellationToken);
            }

            await _blobStore.UploadAsync(
                string.Concat(BlobUploadStore.PostersPrefix, fileName),
                buffer.GetBuffer().AsMemory(0, (int)buffer.Length),
                contentType,
                "public, max-age=31536000, immutable",
                cancellationToken
            );
            return $"{RequestPath}/{fileName}";
        }

        Directory.CreateDirectory(DirectoryPath);
        var fullPath = Path.Combine(DirectoryPath, fileName);

        try
        {
            await using var target = new FileStream(
                fullPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true
            );
            await using var source = file.OpenReadStream();
            await source.CopyToAsync(target, cancellationToken);
        }
        catch
        {
            TryDeleteFile(fullPath);
            throw;
        }

        return $"{RequestPath}/{fileName}";
    }

    /// <summary>Reads a managed poster from Azure Blob Storage (served through <c>/uploads/posters/{fileName}</c>).</summary>
    public Task<BlobUploadStore.BlobObject?> ReadBlobAsync(string fileName, CancellationToken cancellationToken)
    {
        if (_blobStore?.IsEnabled != true || !IsManagedPath($"{RequestPath}/{fileName}"))
        {
            return Task.FromResult<BlobUploadStore.BlobObject?>(null);
        }

        return _blobStore.DownloadAsync(string.Concat(BlobUploadStore.PostersPrefix, fileName), cancellationToken);
    }

    /// <summary>Deletes a stored poster from Azure Blob Storage or local disk. Unmanaged paths are ignored.</summary>
    public Task<bool> TryDeleteAsync(string? posterPath, CancellationToken cancellationToken = default)
    {
        if (!IsManagedPath(posterPath))
        {
            return Task.FromResult(false);
        }

        if (_blobStore?.IsEnabled == true)
        {
            var blobName = string.Concat(BlobUploadStore.PostersPrefix, Path.GetFileName(posterPath!));
            return _blobStore.TryDeleteAsync(blobName, cancellationToken);
        }

        return Task.FromResult(TryDelete(posterPath));
    }

    /// <summary>Deletes a stored poster. Anything that is not a managed poster path is ignored.</summary>
    public bool TryDelete(string? posterPath)
    {
        if (!IsManagedPath(posterPath))
        {
            return false;
        }

        var fullPath = Path.GetFullPath(Path.Combine(DirectoryPath, Path.GetFileName(posterPath!)));
        var root = DirectoryPath.EndsWith(Path.DirectorySeparatorChar)
            ? DirectoryPath
            : DirectoryPath + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return TryDeleteFile(fullPath);
    }

    private static bool TryDeleteFile(string fullPath)
    {
        try
        {
            if (!File.Exists(fullPath))
            {
                return false;
            }

            File.Delete(fullPath);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool MatchesSignature(PosterKind kind, ReadOnlySpan<byte> header) =>
        kind switch
        {
            PosterKind.Png => header.StartsWith(PngSignature),
            PosterKind.Jpeg => header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            PosterKind.WebP => header.Length >= 12
                && header[..4].SequenceEqual("RIFF"u8)
                && header.Slice(8, 4).SequenceEqual("WEBP"u8),
            _ => false,
        };

    [GeneratedRegex("^/uploads/posters/[0-9a-f]{32}\\.(?:png|jpg|webp)\\z", RegexOptions.CultureInvariant)]
    private static partial Regex ManagedPathPattern();

    private enum PosterKind
    {
        None,
        Png,
        Jpeg,
        WebP,
    }
}

/// <summary>Outcome of <see cref="PosterStorage.ValidateAsync"/>.</summary>
public readonly record struct PosterValidationResult(string? Extension, string? Error)
{
    public bool IsValid => Error is null && Extension is not null;

    public static PosterValidationResult Ok(string extension) => new(extension, null);

    public static PosterValidationResult Fail(string error) => new(null, error);
}
