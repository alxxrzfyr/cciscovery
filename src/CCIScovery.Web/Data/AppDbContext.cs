using CCIScovery.Web.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Registration> Registrations => Set<Registration>();
    public DbSet<Bookmark> Bookmarks => Set<Bookmark>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(u => u.FullName).IsRequired().HasMaxLength(120);
            entity.Property(u => u.StudentNumber).HasMaxLength(32);
            entity.Property(u => u.ProgramCode).HasMaxLength(32);

            // Removing an organization must not delete the people who represented it.
            entity
                .HasOne(u => u.Organization)
                .WithMany(o => o.Representatives)
                .HasForeignKey(u => u.OrganizationId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Organization>(entity =>
        {
            entity.HasKey(o => o.OrganizationId);
            entity.Property(o => o.Name).IsRequired().HasMaxLength(150);
            entity.Property(o => o.ShortCode).IsRequired().HasMaxLength(24);
            entity.HasIndex(o => o.ShortCode).IsUnique();
            entity.Property(o => o.Description).IsRequired().HasMaxLength(1000);
            entity.Property(o => o.ContactEmail).HasMaxLength(256);
            entity.Property(o => o.Status).HasConversion<string>().HasMaxLength(32);
        });

        builder.Entity<Event>(entity =>
        {
            entity.HasKey(e => e.EventId);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Description).IsRequired().HasMaxLength(4000);
            entity.Property(e => e.Venue).IsRequired().HasMaxLength(250);
            entity.Property(e => e.VenueMapUrl).HasMaxLength(500);
            entity.Property(e => e.PosterPath).HasMaxLength(300);
            entity.Property(e => e.Category).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.EventType).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.ReturnReason).HasMaxLength(1000);

            // Discovery always filters by status and orders by start date (and filters by EndDateUtc >= nowUtc).
            entity.HasIndex(e => new { e.Status, e.StartDateUtc });
            entity.HasIndex(e => new
            {
                e.Status,
                e.EndDateUtc,
                e.StartDateUtc,
            });

            // Restrict (not cascade) prevents SQL Server multiple cascade path errors.
            entity
                .HasOne(e => e.Organization)
                .WithMany(o => o.Events)
                .HasForeignKey(e => e.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity
                .HasOne(e => e.CreatedByUser)
                .WithMany(u => u.CreatedEvents)
                .HasForeignKey(e => e.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Registration>(entity =>
        {
            entity.HasKey(r => r.RegistrationId);
            entity.Property(r => r.CheckInToken).IsRequired().HasMaxLength(64);
            entity.HasIndex(r => r.CheckInToken).IsUnique();
            entity.Property(r => r.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(r => r.AttendanceStatus).HasConversion<string>().HasMaxLength(32);

            // Key rule from the project brief: one registration per student per event.
            entity.HasIndex(r => new { r.UserId, r.EventId }).IsUnique();
            entity.HasIndex(r => new { r.EventId, r.Status });

            entity
                .HasOne(r => r.User)
                .WithMany(u => u.Registrations)
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity
                .HasOne(r => r.Event)
                .WithMany(e => e.Registrations)
                .HasForeignKey(r => r.EventId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Bookmark>(entity =>
        {
            entity.HasKey(b => b.BookmarkId);
            entity.HasIndex(b => new { b.UserId, b.EventId }).IsUnique();

            entity
                .HasOne(b => b.User)
                .WithMany(u => u.Bookmarks)
                .HasForeignKey(b => b.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity
                .HasOne(b => b.Event)
                .WithMany(e => e.Bookmarks)
                .HasForeignKey(b => b.EventId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
