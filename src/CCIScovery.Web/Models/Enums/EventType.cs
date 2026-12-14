using System.ComponentModel.DataAnnotations;

namespace CCIScovery.Web.Models.Enums;

public enum EventType
{
    [Display(Name = "On Site")]
    OnSite,
    Online,
    Hybrid,
}
