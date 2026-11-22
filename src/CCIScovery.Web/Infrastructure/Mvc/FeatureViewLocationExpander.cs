using Microsoft.AspNetCore.Mvc.Razor;

namespace CCIScovery.Web.Infrastructure.Mvc;

/// <summary>
/// Vertical slicing: a controller's views live beside it in Features/{Controller}/, with shared views in Features/Shared/.
/// </summary>
public sealed class FeatureViewLocationExpander : IViewLocationExpander
{
    public static readonly string[] FeatureLocations =
    [
        "/Features/{1}/{0}.cshtml",
        "/Features/{1}/Views/{0}.cshtml",
        "/Features/Shared/{0}.cshtml",
    ];

    public void PopulateValues(ViewLocationExpanderContext context) { }

    public IEnumerable<string> ExpandViewLocations(
        ViewLocationExpanderContext context,
        IEnumerable<string> viewLocations
    ) => FeatureLocations.Concat(viewLocations);
}
