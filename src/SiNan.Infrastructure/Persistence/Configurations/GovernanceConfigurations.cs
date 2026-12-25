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

internal sealed class ApprovalRequestConfiguration : IEntityTypeConfiguration<ApprovalRequest>
{
    public void Configure(EntityTypeBuilder<ApprovalRequest> builder)
    {
        builder.ToTable("approval_requests", SiNanDbContext.GovernanceSchema);

        builder.HasKey(request => request.Id);
        builder.Ignore(request => request.DomainEvents);

        builder.Property(request => request.Operation).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(request => request.ResourceType).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(request => request.ResourceId).HasMaxLength(256).IsRequired();
        builder.Property(request => request.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(request => request.RequiredApprovals).HasDefaultValue(1).IsRequired();
        builder.OwnsMany(request => request.Decisions, decisions => decisions.ToJson());
        builder.Property(request => request.PayloadJson).IsRequired();
        builder.Property(request => request.RequestedByName).HasMaxLength(64);
        builder.Property(request => request.Reason).HasMaxLength(1024);
        builder.Property(request => request.DecidedByName).HasMaxLength(64);
        builder.Property(request => request.DecisionComment).HasMaxLength(1024);

        builder.HasIndex(request => request.Status);
        builder.HasIndex(request => new { request.ResourceType, request.ResourceId });
    }
}
