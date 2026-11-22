namespace CCIScovery.Web.Infrastructure.Options;

public sealed class FileLoggingOptions
{
    public const string SectionName = "Logging";

    public string FileDirectory { get; init; } = string.Empty;
    public bool DisableFileSink { get; init; }
}
