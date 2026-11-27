namespace CCIScovery.Web.Helpers;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public bool AutoMigrate { get; init; }
    public bool SeedDemoData { get; init; }
}
