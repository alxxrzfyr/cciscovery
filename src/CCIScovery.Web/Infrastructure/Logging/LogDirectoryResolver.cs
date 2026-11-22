namespace CCIScovery.Web.Infrastructure.Logging;

public static class LogDirectoryResolver
{
    private const string SolutionFile = "CCIScovery.sln";

    /// <summary>
    /// Uses Logging:FileDirectory when set. Otherwise writes to the repository-level logs folder when the app runs from the
    /// source tree, and to the content root's logs folder when it does not.
    /// </summary>
    public static string Resolve(IConfiguration configuration, string contentRoot)
    {
        var configured = configuration["Logging:FileDirectory"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured, contentRoot);
        }

        for (var dir = new DirectoryInfo(contentRoot); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, SolutionFile)))
            {
                return Path.Combine(dir.FullName, "logs");
            }
        }

        return Path.Combine(contentRoot, "logs");
    }
}
