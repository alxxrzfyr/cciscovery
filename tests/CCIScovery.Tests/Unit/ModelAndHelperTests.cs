using System.ComponentModel.DataAnnotations;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.Extensions.DependencyInjection;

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

    [Test]
    public void Must_be_true_attribute_validates_booleans_and_emits_client_attribute()
    {
        // Arrange
        var attr = new MustBeTrueAttribute { ErrorMessage = "Must accept terms." };
        var provider = new EmptyModelMetadataProvider();
        var metadata = provider.GetMetadataForProperty(
            typeof(RegisterViewModel),
            nameof(RegisterViewModel.AcceptTerms)
        );
        var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
        var context = new ClientModelValidationContext(
            new Microsoft.AspNetCore.Mvc.ActionContext(),
            metadata,
            provider,
            attributes
        );

        // Act
        attr.AddValidation(context);

        // Assert
        Assert.That(attr.IsValid(true), Is.True);
        Assert.That(attr.IsValid(false), Is.False);
        Assert.That(attr.IsValid(null), Is.False);
        Assert.That(attributes["data-val"], Is.EqualTo("true"));
        Assert.That(attributes["data-val-mustbetrue"], Is.EqualTo("Must accept terms."));
        Assert.That(attributes.ContainsKey("data-val-range"), Is.False);
    }

    [Test]
    public void Auth_view_models_trim_email_inputs()
    {
        // Arrange & Act
        var login = new LoginViewModel { Email = "  user@example.test  " };
        var register = new RegisterViewModel { Email = "\tstudent@example.test\n" };
        var registerOrg = new RegisterOrganizationViewModel { Email = " org@example.test " };

        // Assert
        Assert.That(login.Email, Is.EqualTo("user@example.test"));
        Assert.That(register.Email, Is.EqualTo("student@example.test"));
        Assert.That(registerOrg.Email, Is.EqualTo("org@example.test"));
    }
}
