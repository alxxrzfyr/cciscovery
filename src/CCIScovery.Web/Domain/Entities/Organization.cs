using CCIScovery.Web.Domain.Enums;

namespace CCIScovery.Web.Domain.Entities;

public sealed class Organization
{
    public int OrganizationId { get; set; }

    public string Name
    {
        get;
        set => field = value.Trim();
    } = string.Empty;

    public string ShortCode
    {
        get;
        set => field = value.Trim().ToUpperInvariant();
    } = string.Empty;

    public string Description { get; set; } = string.Empty;
    public string? ContactEmail { get; set; }
    public OrganizationStatus Status { get; set; } = OrganizationStatus.Pending;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<Event> Events { get; set; } = [];
    public ICollection<ApplicationUser> Representatives { get; set; } = [];
}
