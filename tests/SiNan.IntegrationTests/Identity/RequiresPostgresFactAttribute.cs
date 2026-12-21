using Xunit;

namespace SiNan.IntegrationTests.Identity;

/// <summary>
/// Marks a test that needs a real PostgreSQL server. The connection string is
/// read from SINAN_TEST_DATABASE; when it is missing the test is skipped so that
/// the default test run stays hermetic.
/// </summary>
public sealed class RequiresPostgresFactAttribute : FactAttribute
{
    public RequiresPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SINAN_TEST_DATABASE")))
        {
            Skip = "Set SINAN_TEST_DATABASE (for example Host=127.0.0.1;Port=5432;Database=postgres;Username=sinan;Password=sinan) to run PostgreSQL backed tests.";
        }
    }
}
