using Microsoft.EntityFrameworkCore;
using SiNan.Infrastructure.Persistence.Entities;

namespace SiNan.Infrastructure.Persistence;

/// <summary>
/// Platform database context. Every domain owns its own schema; this context only
/// contains platform level tables in Phase 1 (the transactional outbox).
/// </summary>
public sealed class SiNanDbContext(DbContextOptions<SiNanDbContext> options) : DbContext(options)
{
    public const string PlatformSchema = "platform";

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(PlatformSchema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SiNanDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
