using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SiNan.Domain.Audit;

namespace SiNan.Infrastructure.Persistence.Configurations;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_entries", SiNanDbContext.AuditSchema);

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.ActorName).HasMaxLength(64);
        builder.Property(entry => entry.OperationType).HasMaxLength(64).IsRequired();
        builder.Property(entry => entry.ResourceType).HasMaxLength(64).IsRequired();
        builder.Property(entry => entry.ResourceId).HasMaxLength(256);
        builder.Property(entry => entry.BeforeJson).HasColumnType("jsonb");
        builder.Property(entry => entry.AfterJson).HasColumnType("jsonb");
        builder.Property(entry => entry.Source).HasMaxLength(64);
        builder.Property(entry => entry.TraceId).HasMaxLength(64);
        builder.Property(entry => entry.Result).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(entry => entry.FailureReason).HasMaxLength(1024);
        builder.Property(entry => entry.RequestMethod).HasMaxLength(16);
        builder.Property(entry => entry.RequestPath).HasMaxLength(512);

        builder.HasIndex(entry => entry.OccurredAt);
        builder.HasIndex(entry => new { entry.ResourceType, entry.ResourceId });
        builder.HasIndex(entry => entry.ActorId);
    }
}
