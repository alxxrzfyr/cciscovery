using System.Text.RegularExpressions;

namespace CCIScovery.Web.Infrastructure.Display;

public static partial class EnumExtensions
{
    /// <summary>Turns PascalCase enum names into readable labels, for example "TechTalk" into "Tech Talk".</summary>
    public static string Label(this Enum value) => PascalBoundary().Replace(value.ToString(), " $1");

    [GeneratedRegex("(?<=[a-z])([A-Z])")]
    private static partial Regex PascalBoundary();
}
