using Microsoft.EntityFrameworkCore;
using SiNan.Domain.Audit;
using SiNan.Domain.Configuration;
using SiNan.Domain.Governance;
using SiNan.Domain.Identity;
using SiNan.Infrastructure.Persistence.Entities;
using SiNan.Domain.Registry;

namespace SiNan.Infrastructure.Persistence;

/// <summary>
/// Platform database context. Every domain owns its own schema; this context only
/// contains platform level tables in Phase 1 (the transactional outbox).
/// </summary>
public sealed class SiNanDbContext(DbContextOptions<SiNanDbContext> options) : DbContext(options)
{
    public const string PlatformSchema = "platform";

    public const string IdentitySchema = "identity";

    public const string GovernanceSchema = "governance";

    public const string AuditSchema = "audit";

    public const string ConfigurationSchema = "config";

    public const string RegistrySchema = "registry";

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<AccessKey> AccessKeys => Set<AccessKey>();

    public DbSet<ResourceGrant> ResourceGrants => Set<ResourceGrant>();

    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<ConfigScope> ConfigScopes => Set<ConfigScope>();

    public DbSet<ConfigItem> ConfigItems => Set<ConfigItem>();

    public DbSet<ConfigVersion> ConfigVersions => Set<ConfigVersion>();

    public DbSet<ConfigRelease> ConfigReleases => Set<ConfigRelease>();

    public DbSet<ConfigReleaseHistory> ConfigReleaseHistory => Set<ConfigReleaseHistory>();

    public DbSet<ConfigGrayRule> ConfigGrayRules => Set<ConfigGrayRule>();

    public DbSet<ServiceDefinition> Services => Set<ServiceDefinition>();

    public DbSet<ServiceInstance> ServiceInstances => Set<ServiceInstance>();

    public DbSet<EphemeralInstanceSnapshot> EphemeralInstanceSnapshots => Set<EphemeralInstanceSnapshot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(PlatformSchema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SiNanDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
