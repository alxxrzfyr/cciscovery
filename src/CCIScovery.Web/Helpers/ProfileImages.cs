using System.Globalization;
using Microsoft.AspNetCore.Mvc;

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

        public IActionResult Read()
        {
            try
            {
                var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                var type = stream.ReadByte() switch
                {
                    0x89 => "image/png",
                    0xFF => "image/jpeg",
                    'R' => "image/webp",
                    _ => null,
                };
                if (type is null)
                {
                    stream.Dispose();
                    return new NotFoundResult();
                }
                stream.Position = 0;
                return new FileStreamResult(stream, type);
            }
            catch (IOException)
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
                    if (Exists)
                    {
                        File.Delete(path);
                    }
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
