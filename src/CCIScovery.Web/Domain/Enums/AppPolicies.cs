namespace CCIScovery.Web.Domain.Enums;

/// <summary>Named authorization policies, so controllers never repeat role strings.</summary>
public static class AppPolicies
{
    public const string RequireStudent = "RequireStudent";
    public const string RequireOrganization = "RequireOrganization";
    public const string RequireAdministrator = "RequireAdministrator";
    public const string RequireOrganizerOrAdmin = "RequireOrganizerOrAdmin";
}
