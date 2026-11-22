namespace CCIScovery.Web.Domain.Entities;

public sealed class Bookmark
{
    public int BookmarkId { get; set; }

    public int UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public int EventId { get; set; }
    public Event Event { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
