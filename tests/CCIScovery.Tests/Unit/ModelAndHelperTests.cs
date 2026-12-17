using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;

namespace CCIScovery.Tests.Unit;

[TestFixture]
public sealed class ModelAndHelperTests
{
    private static IEnumerable<TestCaseData> EnumLabelCases
    {
        get
        {
            yield return new TestCaseData(EventCategory.TechTalk, "Tech Talk");
            yield return new TestCaseData(EventType.OnSite, "On Site");
            yield return new TestCaseData(EventCategory.Workshop, "Workshop");
            yield return new TestCaseData(EventCategory.GeneralAssembly, "General Assembly");
        }
    }

    [TestCaseSource(nameof(EnumLabelCases))]
    public void Enum_labels_split_pascal_case_words(Enum value, string expected)
    {
        // Arrange & Act
        var label = value.Label();

        // Assert
        Assert.That(label, Is.EqualTo(expected));
    }

    [Test]
    public void Philippine_time_converts_utc_to_utc_plus_8()
    {
        // Arrange
        var utc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        // Act
        var local = PhilippineTime.ToLocal(utc);

        // Assert
        Assert.That(local, Is.EqualTo(new DateTime(2026, 12, 1, 8, 0, 0)));
    }

    [Test]
    public void Search_criteria_page_never_drops_below_one_and_short_code_is_normalized()
    {
        // Arrange & Act
        var criteria = new EventSearchCriteria { Page = -5 };
        var org = new Organization { ShortCode = "  awscc  ", Name = "  AWS Cloud Club  " };

        // Assert
        Assert.That(criteria.Page, Is.EqualTo(1));
        Assert.That(org.ShortCode, Is.EqualTo("AWSCC"));
        Assert.That(org.Name, Is.EqualTo("AWS Cloud Club"));
    }
}
