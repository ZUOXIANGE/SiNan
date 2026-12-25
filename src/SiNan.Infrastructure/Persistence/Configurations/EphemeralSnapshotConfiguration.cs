using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SiNan.Infrastructure.Persistence.Entities;

namespace SiNan.Infrastructure.Persistence.Configurations;

internal sealed class EphemeralSnapshotConfiguration : IEntityTypeConfiguration<EphemeralInstanceSnapshot>
{
    public void Configure(EntityTypeBuilder<EphemeralInstanceSnapshot> builder)
    {
        builder.ToTable("ephemeral_instance_snapshots", SiNanDbContext.RegistrySchema);
        builder.HasKey(snapshot => new { snapshot.ServiceKey, snapshot.InstanceId });
        builder.Property(snapshot => snapshot.ServiceKey).HasMaxLength(512).IsRequired();
        builder.Property(snapshot => snapshot.InstanceId).HasMaxLength(256).IsRequired();
        builder.Property(snapshot => snapshot.Payload).IsRequired();
        builder.Property(snapshot => snapshot.UpdatedAt).IsRequired();
        builder.HasIndex(snapshot => snapshot.ExpiresAtUnixMs);
    }
}
