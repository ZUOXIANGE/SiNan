using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SiNan.IntegrationTests;

/// <summary>
/// Boots the web host without PostgreSQL and Redis so that smoke tests stay
/// hermetic. Dependency backed behaviour is covered by the integration suites of
/// the later phases.
/// </summary>
public sealed class SiNanWebAppFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Infrastructure:Database:Enabled", "false");
        builder.UseSetting("Infrastructure:Database:MigrateOnStartup", "false");
        builder.UseSetting("Infrastructure:Redis:Enabled", "false");
        builder.UseSetting("Infrastructure:Outbox:Enabled", "false");
        builder.UseSetting("Jwt:Issuer", "sinan-tests");
        builder.UseSetting("Jwt:Audience", "sinan-tests");
        builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-0123456789abcdef");
    }
}
