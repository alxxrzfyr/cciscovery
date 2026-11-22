using CCIScovery.Web.Domain.Entities;
using CCIScovery.Web.Domain.Enums;
using CCIScovery.Web.Features.Events;
using CCIScovery.Web.Infrastructure.Display;
using CCIScovery.Web.Infrastructure.Mvc;

namespace CCIScovery.Tests.Unit;

public sealed class FeatureViewLocationExpanderTests
{
    [Fact]
    public void Feature_locations_come_first_in_slice_then_shared_order_followed_by_the_defaults()
    {
        var defaults = new[] { "/Views/{1}/{0}.cshtml", "/Views/Shared/{0}.cshtml" };

        var result = new FeatureViewLocationExpander().ExpandViewLocations(null!, defaults).ToArray();

        Assert.Equal(
            new[]
            {
                "/Features/{1}/{0}.cshtml",
                "/Features/{1}/Views/{0}.cshtml",
                "/Features/Shared/{0}.cshtml",
                "/Views/{1}/{0}.cshtml",
                "/Views/Shared/{0}.cshtml",
            },
            result
        );
    }

    [Theory]
    [InlineData(EventCategory.TechTalk, "Tech Talk")]
    [InlineData(EventType.OnSite, "On Site")]
    [InlineData(EventCategory.Workshop, "Workshop")]
    [InlineData(EventCategory.GeneralAssembly, "General Assembly")]
    public void Enum_labels_split_pascal_case_words(Enum value, string expected) =>
        Assert.Equal(expected, value.Label());

    [Fact]
    public void Search_criteria_page_never_drops_below_one_and_short_code_is_normalized()
    {
        var criteria = new EventSearchCriteria { Page = -5 };
        var org = new Organization { ShortCode = "  awscc  ", Name = "  AWS Cloud Club  " };

        Assert.Equal(1, criteria.Page);
        Assert.Equal("AWSCC", org.ShortCode);
        Assert.Equal("AWS Cloud Club", org.Name);
    }
}
