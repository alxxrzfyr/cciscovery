using System.ComponentModel.DataAnnotations;

namespace CCIScovery.Web.Models.Enums;

public enum EventCategory
{
    Workshop,
    Seminar,
    Hackathon,

    [Display(Name = "Tech Talk")]
    TechTalk,

    [Display(Name = "General Assembly")]
    GeneralAssembly,

    [Display(Name = "Community Event")]
    CommunityEvent,
}
