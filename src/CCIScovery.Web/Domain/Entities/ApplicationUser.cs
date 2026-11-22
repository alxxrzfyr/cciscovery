using Microsoft.AspNetCore.Identity;

namespace CCIScovery.Web.Domain.Entities;

public sealed class ApplicationUser : IdentityUser<int>
{
    public string FullName
    {
        get;
        set => field = value.Trim();
    } = string.Empty;

    public string? StudentNumber { get; set; }
    public string? ProgramCode { get; set; }

    /// <summary>Set only for organization representatives; links the account to the organization it may publish for.</summary>
    public int? OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<Registration> Registrations { get; set; } = [];
    public ICollection<Bookmark> Bookmarks { get; set; } = [];
    public ICollection<Event> CreatedEvents { get; set; } = [];
}
