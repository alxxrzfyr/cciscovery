using CCIScovery.Web.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CCIScovery.Web.Infrastructure.Data.Configurations;

public sealed class RegistrationConfiguration : IEntityTypeConfiguration<Registration>
{
    public void Configure(EntityTypeBuilder<Registration> builder)
    {
        builder.HasKey(r => r.RegistrationId);
        builder.Property(r => r.CheckInToken).IsRequired().HasMaxLength(64);
        builder.HasIndex(r => r.CheckInToken).IsUnique();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(r => r.AttendanceStatus).HasConversion<string>().HasMaxLength(32);

        // Key rule from the project brief: one registration per student per event.
        builder.HasIndex(r => new { r.UserId, r.EventId }).IsUnique();

        builder
            .HasOne(r => r.User)
            .WithMany(u => u.Registrations)
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasOne(r => r.Event)
            .WithMany(e => e.Registrations)
            .HasForeignKey(r => r.EventId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
