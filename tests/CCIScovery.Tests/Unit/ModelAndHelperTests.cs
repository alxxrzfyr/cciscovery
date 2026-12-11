using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;

namespace CCIScovery.Tests.Unit;

public sealed class ModelAndHelperTests
{
    [Theory]
    [InlineData(EventCategory.TechTalk, "Tech Talk")]
    [InlineData(EventType.OnSite, "On Site")]
    [InlineData(EventCategory.Workshop, "Workshop")]
    [InlineData(EventCategory.GeneralAssembly, "General Assembly")]
    public void Enum_labels_split_pascal_case_words(Enum value, string expected) =>
        Assert.Equal(expected, value.Label());

    [Fact]
    public void Philippine_time_converts_utc_to_utc_plus_8()
    {
        var utc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        Assert.Equal(new DateTime(2026, 12, 1, 8, 0, 0), PhilippineTime.ToLocal(utc));
    }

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
