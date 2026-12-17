using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Web.Models;

public sealed class Event
{
    public int EventId { get; set; }

    public int OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public int CreatedByUserId { get; set; }
    public ApplicationUser CreatedByUser { get; set; } = null!;

    public string Title
    {
        get;
        set => field = value.Trim();
    } = string.Empty;

    public string Description { get; set; } = string.Empty;
    public EventCategory Category { get; set; }
    public EventType EventType { get; set; }

    /// <summary>All timestamps are stored in UTC and converted to Philippine time only when rendered.</summary>
    public DateTime StartDateUtc { get; set; }
    public DateTime EndDateUtc { get; set; }
    public DateTime RegistrationDeadlineUtc { get; set; }

    public string Venue { get; set; } = string.Empty;
    public string? VenueMapUrl { get; set; }

    /// <summary>Optional organizer-uploaded poster, e.g. <c>/uploads/posters/&lt;guid&gt;.png</c>. Null uses the generated artwork.</summary>
    public string? PosterPath { get; set; }
    public int Capacity { get; set; }
    public EventStatus Status { get; set; } = EventStatus.Draft;
    public string? ReturnReason { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; set; }

    public ICollection<Registration> Registrations { get; set; } = [];
    public ICollection<Bookmark> Bookmarks { get; set; } = [];
}
