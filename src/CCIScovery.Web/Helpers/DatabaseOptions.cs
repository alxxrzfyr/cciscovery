namespace CCIScovery.Web.Helpers;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public bool AutoMigrate { get; init; }
    public bool SeedDemoData { get; init; }
    public bool SeedOrganizations { get; init; }
    public bool SeedSampleEvents { get; init; }
    public string? BootstrapAdminEmail { get; init; }
    public string? BootstrapAdminPassword { get; init; }
    public string? BootstrapAdminFullName { get; init; }
}
