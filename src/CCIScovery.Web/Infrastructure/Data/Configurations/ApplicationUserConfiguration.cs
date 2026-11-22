using CCIScovery.Web.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CCIScovery.Web.Infrastructure.Data.Configurations;

public sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(u => u.FullName).IsRequired().HasMaxLength(120);
        builder.Property(u => u.StudentNumber).HasMaxLength(32);
        builder.Property(u => u.ProgramCode).HasMaxLength(32);

        // Removing an organization must not delete the people who represented it.
        builder
            .HasOne(u => u.Organization)
            .WithMany(o => o.Representatives)
            .HasForeignKey(u => u.OrganizationId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
