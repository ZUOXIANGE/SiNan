using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SiNan.Infrastructure.Persistence;

/// <summary>
/// Design-time factory used by <c>dotnet ef</c>. The connection string is taken
/// from the SINAN_DATABASE_CONNECTION environment variable so that migrations
/// never depend on the host configuration.
/// </summary>
public sealed class SiNanDbContextFactory : IDesignTimeDbContextFactory<SiNanDbContext>
{
    private const string DefaultConnectionString =
        "Host=127.0.0.1;Port=5432;Database=sinan;Username=sinan;Password=sinan";

    public SiNanDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("SINAN_DATABASE_CONNECTION") ?? DefaultConnectionString;

        var options = new DbContextOptionsBuilder<SiNanDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new SiNanDbContext(options);
    }
}
