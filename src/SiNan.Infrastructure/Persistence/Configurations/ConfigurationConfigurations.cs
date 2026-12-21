using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SiNan.Domain.Configuration;

namespace SiNan.Infrastructure.Persistence.Configurations;

internal sealed class ConfigScopeConfiguration : IEntityTypeConfiguration<ConfigScope>
{
    public void Configure(EntityTypeBuilder<ConfigScope> builder)
    {
        builder.ToTable("scopes", SiNanDbContext.ConfigurationSchema);

        builder.HasKey(scope => scope.Id);
        builder.Ignore(scope => scope.DomainEvents);
        builder.Ignore(scope => scope.NotificationKey);

        builder.Property(scope => scope.Protocol).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(scope => scope.Format).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(scope => scope.AppId).HasMaxLength(64);
        builder.Property(scope => scope.Environment).HasMaxLength(32);
        builder.Property(scope => scope.Cluster).HasMaxLength(64);
        builder.Property(scope => scope.NamespaceName).HasMaxLength(64);
        builder.Property(scope => scope.NamespaceId).HasMaxLength(128);
        builder.Property(scope => scope.Group).HasMaxLength(128);
        builder.Property(scope => scope.DataId).HasMaxLength(256);
        builder.Property(scope => scope.DraftContent).HasColumnType("text");
        builder.Property(scope => scope.IsPublic).HasDefaultValue(false);

        builder.HasIndex(scope => new { scope.AppId, scope.Environment, scope.Cluster, scope.NamespaceName })
            .IsUnique()
            .HasFilter("\"Protocol\" = 'Apollo'");

        builder.HasIndex(scope => new { scope.NamespaceId, scope.Group, scope.DataId })
            .IsUnique()
            .HasFilter("\"Protocol\" = 'Nacos'");

        // Optimistic concurrency for publishes and draft updates. Npgsql maps a
        // uint concurrency token that is generated on add or update to xmin.
        builder.Property(scope => scope.RowVersion)
            .IsConcurrencyToken()
            .ValueGeneratedOnAddOrUpdate();
    }
}

internal sealed class ConfigItemConfiguration : IEntityTypeConfiguration<ConfigItem>
{
    public void Configure(EntityTypeBuilder<ConfigItem> builder)
    {
        builder.ToTable("items", SiNanDbContext.ConfigurationSchema);

        builder.HasKey(item => item.Id);

        builder.Property(item => item.Key).HasMaxLength(128).IsRequired();
        builder.Property(item => item.Value).HasColumnType("text");
        builder.Property(item => item.Type).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(item => item.Comment).HasMaxLength(1024);
        builder.Property(item => item.UpdatedBy).HasMaxLength(64);

        builder.HasIndex(item => new { item.ScopeId, item.Key }).IsUnique();
    }
}

internal sealed class ConfigVersionConfiguration : IEntityTypeConfiguration<ConfigVersion>
{
    public void Configure(EntityTypeBuilder<ConfigVersion> builder)
    {
        builder.ToTable("versions", SiNanDbContext.ConfigurationSchema);

        builder.HasKey(version => version.Id);

        // The item snapshot is persisted as JSON and rehydrated by the store.
        builder.Ignore(version => version.Items);
        builder.Property<string>("ItemsJson").HasColumnType("jsonb");

        builder.Property(version => version.Format).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(version => version.Content).HasColumnType("text");
        builder.Property(version => version.Md5).HasMaxLength(64);
        builder.Property(version => version.Tag).HasMaxLength(128);
        builder.Property(version => version.Comment).HasMaxLength(1024);
        builder.Property(version => version.CreatedBy).HasMaxLength(64);

        builder.HasIndex(version => new { version.ScopeId, version.Version }).IsUnique();
    }
}

internal sealed class ConfigReleaseConfiguration : IEntityTypeConfiguration<ConfigRelease>
{
    public void Configure(EntityTypeBuilder<ConfigRelease> builder)
    {
        builder.ToTable("releases", SiNanDbContext.ConfigurationSchema);

        builder.HasKey(release => release.Id);

        builder.Property(release => release.ReleaseKey).HasMaxLength(256).IsRequired();
        builder.Property(release => release.Name).HasMaxLength(128);
        builder.Property(release => release.Comment).HasMaxLength(1024);
        builder.Property(release => release.ConfigurationsJson).HasColumnType("jsonb");
        builder.Property(release => release.Content).HasColumnType("text");
        builder.Property(release => release.Md5).HasMaxLength(64);
        builder.Property(release => release.PublishedBy).HasMaxLength(64);
        builder.Property(release => release.BranchName).HasMaxLength(64);

        builder.HasIndex(release => release.ReleaseKey).IsUnique();
        builder.HasIndex(release => new { release.ScopeId, release.Version });
    }
}

internal sealed class ConfigReleaseHistoryConfiguration : IEntityTypeConfiguration<ConfigReleaseHistory>
{
    public void Configure(EntityTypeBuilder<ConfigReleaseHistory> builder)
    {
        builder.ToTable("release_history", SiNanDbContext.ConfigurationSchema);

        builder.HasKey(history => history.Id);

        builder.Property(history => history.Operation).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(history => history.OperationContext).HasColumnType("jsonb");
        builder.Property(history => history.Operator).HasMaxLength(64);

        builder.HasIndex(history => new { history.ScopeId, history.OccurredAt });
    }
}

internal sealed class ConfigGrayRuleConfiguration : IEntityTypeConfiguration<ConfigGrayRule>
{
    public void Configure(EntityTypeBuilder<ConfigGrayRule> builder)
    {
        builder.ToTable("gray_rules", SiNanDbContext.ConfigurationSchema);

        builder.HasKey(rule => rule.Id);

        builder.Property(rule => rule.BranchName).HasMaxLength(64).IsRequired();
        builder.Property(rule => rule.RulesJson).HasColumnType("jsonb");
        builder.Property(rule => rule.BranchStatus).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(rule => rule.UpdatedBy).HasMaxLength(64);

        builder.HasIndex(rule => new { rule.ScopeId, rule.BranchName }).IsUnique();
    }
}
