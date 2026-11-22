using CCIScovery.Web.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CCIScovery.Web.Infrastructure.Data.Configurations;

public sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder.HasKey(o => o.OrganizationId);
        builder.Property(o => o.Name).IsRequired().HasMaxLength(150);
        builder.Property(o => o.ShortCode).IsRequired().HasMaxLength(24);
        builder.HasIndex(o => o.ShortCode).IsUnique();
        builder.Property(o => o.Description).IsRequired().HasMaxLength(1000);
        builder.Property(o => o.ContactEmail).HasMaxLength(256);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(32);
    }
}
