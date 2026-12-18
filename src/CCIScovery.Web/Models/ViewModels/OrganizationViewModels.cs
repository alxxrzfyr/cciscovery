using System.ComponentModel.DataAnnotations;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CCIScovery.Web.Models.ViewModels;

public sealed class OrganizationEventInputModel
{
    [BindNever]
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
    [StringLength(250, MinimumLength = 2)]
    public string Venue { get; set; } = string.Empty;

    [Display(Name = "Venue map URL (https)")]
    [StringLength(500)]
    public string? VenueMapUrl { get; set; }

    [Range(1, 10000)]
    public int Capacity { get; set; } = 1;

    /// <summary>Optional PNG, JPG or WebP poster (max 5 MB); validated server-side by PosterStorage.</summary>
    [Display(Name = "Poster image")]
    public IFormFile? PosterFile { get; set; }

    /// <summary>Edit only: clears the saved poster and returns the event to its generated artwork.</summary>
    public bool RemovePoster { get; set; }

    [BindNever]
    public string? ExistingPosterPath { get; set; }

    [BindNever]
    public EventStatus EventStatus { get; set; } = EventStatus.Draft;

    [BindNever]
    public string? ReturnReason { get; set; }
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
    int TotalPages = 1,
    EventStatus EventStatus = EventStatus.Draft,
    OrganizationStatus OrganizationStatus = OrganizationStatus.Pending,
    EventType EventType = EventType.OnSite
);

public sealed class OrganizationProfileInputModel
{
    [BindNever]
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

    [BindNever]
    public OrganizationStatus Status { get; set; }
}

public sealed class OrganizationPublicProfileViewModel
{
    public required int OrganizationId { get; init; }
    public required string Name { get; init; }
    public required string ShortCode { get; init; }
    public required string Description { get; init; }
    public string? ContactEmail { get; init; }
    public bool HasLogo { get; init; }
    public required IReadOnlyList<EventCardViewModel> Events { get; init; }
    public string Scope { get; init; } = ApprovedEventScopes.All;
    public int AllCount { get; init; }
    public int UpcomingCount { get; init; }
    public int PastCount { get; init; }
    public int Page { get; init; } = 1;
    public int TotalPages { get; init; } = 1;
}
