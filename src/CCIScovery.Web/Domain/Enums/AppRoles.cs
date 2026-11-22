using System.Collections.Immutable;

namespace CCIScovery.Web.Domain.Enums;

/// <summary>Role names stored in the Identity role table. One application, three experiences.</summary>
public static class AppRoles
{
    public const string Student = "Student";
    public const string Organization = "Organization";
    public const string Administrator = "Administrator";

    public static readonly ImmutableArray<string> All = [Student, Organization, Administrator];
}
