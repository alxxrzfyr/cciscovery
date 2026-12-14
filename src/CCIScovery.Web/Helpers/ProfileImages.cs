using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace CCIScovery.Web.Helpers;

/// <summary>Keep profile images outside the static web root. Only server-resolved IDs can name files.</summary>
public sealed class ProfileImages(IWebHostEnvironment environment, IConfiguration configuration)
{
    private readonly string directory = Path.GetFullPath(
        configuration["Uploads:ProfileDirectory"] ?? Path.Combine(environment.ContentRootPath, "App_Data", "profiles")
    );

    public ImageFile Student(int id) =>
        new(Path.Combine(directory, "student-" + id.ToString(CultureInfo.InvariantCulture) + ".image"));

    public ImageFile Organization(int id) =>
        new(Path.Combine(directory, "org-" + id.ToString(CultureInfo.InvariantCulture) + ".image"));

    public sealed class ImageFile(string path)
    {
        public bool Exists => File.Exists(path);

        /// <summary>
        /// Reads the image fully into memory so no file handle outlives this call. A replace or delete can then never
        /// race with a response that is still streaming from disk. The result carries an ETag and Last-Modified so a
        /// browser can revalidate with a cheap 304 instead of downloading the image again.
        /// </summary>
        public async Task<IActionResult> ReadAsync(CancellationToken cancellationToken)
        {
            try
            {
                byte[] bytes;
                DateTimeOffset modified;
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
                    if (stream.Length is <= 0 or > PosterStorage.MaxBytes)
                    {
                        return new NotFoundResult();
                    }
                    bytes = new byte[stream.Length];
                    await stream.ReadExactlyAsync(bytes, cancellationToken);
                    modified = File.GetLastWriteTimeUtc(path);
                }

                var type = bytes[0] switch
                {
                    0x89 => "image/png",
                    0xFF => "image/jpeg",
                    (byte)'R' => "image/webp",
                    _ => null,
                };
                if (type is null)
                {
                    return new NotFoundResult();
                }

                // Truncate to whole seconds so the validator matches the Last-Modified header the client sends back.
                modified = new DateTimeOffset(
                    modified.Ticks - (modified.Ticks % TimeSpan.TicksPerSecond),
                    TimeSpan.Zero
                );
                var tag = string.Create(CultureInfo.InvariantCulture, $"\"{bytes.Length:x}-{modified.UtcTicks:x}\"");
                return new FileContentResult(bytes, type)
                {
                    LastModified = modified,
                    EntityTag = new EntityTagHeaderValue(tag),
                };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException)
            {
                return new NotFoundResult();
            }
        }

        public async Task<string?> UpdateAsync(IFormFile? image, bool remove, CancellationToken cancellationToken)
        {
            try
            {
                if (remove)
                {
                    // Reads never keep the file open, so deleting cannot collide with an in-flight response.
                    File.Delete(path);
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
                }
                finally
                {
                    File.Delete(temporary);
                }
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return "Your image could not be updated. Please try again.";
            }
        }
    }
}
