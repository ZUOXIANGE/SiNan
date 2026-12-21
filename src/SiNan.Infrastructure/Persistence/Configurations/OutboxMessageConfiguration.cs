using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SiNan.Infrastructure.Persistence.Entities;

namespace SiNan.Infrastructure.Persistence.Configurations;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages", SiNanDbContext.PlatformSchema);

        builder.HasKey(message => message.Id);

        builder.Property(message => message.EventId).HasMaxLength(64).IsRequired();
        builder.Property(message => message.EventType).HasMaxLength(128).IsRequired();
        builder.Property(message => message.Namespace).HasMaxLength(128).IsRequired();
        builder.Property(message => message.ResourceId).HasMaxLength(256).IsRequired();
        builder.Property(message => message.Source).HasMaxLength(128).IsRequired();
        builder.Property(message => message.CorrelationId).HasMaxLength(128);
        builder.Property(message => message.Payload).HasColumnType("jsonb").IsRequired();
        builder.Property(message => message.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(message => message.LastError).HasMaxLength(1024);

        builder.HasIndex(message => message.EventId).IsUnique();
        builder.HasIndex(message => new { message.Status, message.NextAttemptAt });
    }
}
