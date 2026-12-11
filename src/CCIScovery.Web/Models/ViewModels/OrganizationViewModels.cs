using System.ComponentModel.DataAnnotations;
using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Web.Models.ViewModels;

public sealed class OrganizationEventInputModel
{
    public int? EventId { get; set; }

    [Required]
    [StringLength(200, MinimumLength = 3)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [StringLength(4000, MinimumLength = 10)]
    public string Description { get; set; } = string.Empty;

    [Required]
    public EventCategory? Category { get; set; }

    [Required]
    [Display(Name = "Event type")]
    public EventType? EventType { get; set; }

    [Required]
    [Display(Name = "Start date and time (Philippine time)")]
    public DateTime? StartDateLocal { get; set; }

    [Required]
    [Display(Name = "End date and time (Philippine time)")]
    public DateTime? EndDateLocal { get; set; }

    [Required]
    [Display(Name = "Registration deadline (Philippine time)")]
    public DateTime? RegistrationDeadlineLocal { get; set; }

    [Required]
    [StringLength(250)]
    public string Venue { get; set; } = string.Empty;

    [Display(Name = "Venue map URL (https)")]
    [StringLength(500)]
    public string? VenueMapUrl { get; set; }

    [Range(1, 10000)]
    public int Capacity { get; set; } = 1;
}

public sealed record EventParticipantRowViewModel(
    int RegistrationId,
    string FullName,
    string? StudentNumber,
    string? ProgramCode,
    AttendanceStatus AttendanceStatus,
    DateTime RegisteredAtUtc
);

public sealed record EventParticipantsViewModel(
    int EventId,
    string EventTitle,
    int Capacity,
    int ConfirmedCount,
    int RemainingSeats,
    IReadOnlyList<EventParticipantRowViewModel> Participants,
    int Page = 1,
    int TotalPages = 1
);

public sealed class OrganizationProfileInputModel
{
    public int OrganizationId { get; set; }

    [Required]
    [StringLength(150, MinimumLength = 3)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [StringLength(24, MinimumLength = 2)]
    public string ShortCode { get; set; } = string.Empty;

    [Required]
    [StringLength(1000, MinimumLength = 10)]
    public string Description { get; set; } = string.Empty;

    [EmailAddress]
    [StringLength(256)]
    public string? ContactEmail { get; set; }

    public OrganizationStatus Status { get; set; }
}
