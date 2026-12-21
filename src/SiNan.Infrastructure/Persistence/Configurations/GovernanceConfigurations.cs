using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SiNan.Domain.Governance;

namespace SiNan.Infrastructure.Persistence.Configurations;

internal sealed class ResourceGrantConfiguration : IEntityTypeConfiguration<ResourceGrant>
{
    public void Configure(EntityTypeBuilder<ResourceGrant> builder)
    {
        builder.ToTable("resource_grants", SiNanDbContext.GovernanceSchema);

        builder.HasKey(grant => grant.Id);
        builder.Ignore(grant => grant.DomainEvents);

        builder.Property(grant => grant.SubjectType).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(grant => grant.ResourceType).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(grant => grant.ResourceId).HasMaxLength(256).IsRequired();
        builder.Property(grant => grant.Actions).HasConversion<string>().HasMaxLength(128).IsRequired();
        builder.Property(grant => grant.CreatedBy).HasMaxLength(64);

        builder.HasIndex(grant => new { grant.SubjectType, grant.SubjectId });
        builder.HasIndex(grant => new { grant.ResourceType, grant.ResourceId });
    }
}
