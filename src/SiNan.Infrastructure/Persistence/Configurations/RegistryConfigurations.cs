using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SiNan.Domain.Registry;

namespace SiNan.Infrastructure.Persistence.Configurations;

internal sealed class ServiceDefinitionConfiguration : IEntityTypeConfiguration<ServiceDefinition>
{
    public void Configure(EntityTypeBuilder<ServiceDefinition> builder)
    {
        builder.ToTable("services", SiNanDbContext.RegistrySchema);

        builder.HasKey(service => service.Id);
        builder.Ignore(service => service.DomainEvents);
        builder.Ignore(service => service.GroupedName);
        builder.Ignore(service => service.ServiceKey);

        builder.Property(service => service.NamespaceId).HasMaxLength(128).IsRequired();
        builder.Property(service => service.GroupName).HasMaxLength(128).IsRequired();
        builder.Property(service => service.ServiceName).HasMaxLength(256).IsRequired();

        builder.HasIndex(service => new { service.NamespaceId, service.GroupName, service.ServiceName }).IsUnique();
    }
}

internal sealed class ServiceInstanceConfiguration : IEntityTypeConfiguration<ServiceInstance>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<ServiceInstance> builder)
    {
        builder.ToTable("instances", SiNanDbContext.RegistrySchema);

        builder.HasKey(instance => instance.Id);

        builder.Property(instance => instance.Ip).HasMaxLength(64).IsRequired();
        builder.Property(instance => instance.ClusterName).HasMaxLength(128).IsRequired();
        builder.Property(instance => instance.Metadata)
            .HasConversion(
                value => JsonSerializer.Serialize(value, Json),
                value => JsonSerializer.Deserialize<Dictionary<string, string>>(value, Json) ?? new Dictionary<string, string>())
            .HasColumnType("jsonb");

        // Only persistent instances are stored here; ephemeral instances live in
        // the high frequency state store.
        builder.HasIndex(instance => new { instance.ServiceId, instance.Ip, instance.Port, instance.ClusterName }).IsUnique();
        builder.HasIndex(instance => instance.ServiceId);
    }
}
