using Xunit;

namespace SiNan.IntegrationTests.Containers;

/// <summary>
/// Marks a test that needs both a real PostgreSQL server and a Docker endpoint
/// for Testcontainers. It is skipped when either is missing so that the default
/// test run stays hermetic.
/// </summary>
public sealed class RequiresContainersFactAttribute : FactAttribute
{
    public RequiresContainersFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SINAN_TEST_DATABASE")))
        {
            Skip = "Set SINAN_TEST_DATABASE (for example Host=127.0.0.1;Port=5432;Database=postgres;Username=sinan;Password=sinan) to run PostgreSQL backed tests.";
            return;
        }

        if (!DockerAvailability.IsAvailable)
        {
            Skip = "No Docker endpoint was found; container backed tests need Docker for Testcontainers.";
        }
    }
}
