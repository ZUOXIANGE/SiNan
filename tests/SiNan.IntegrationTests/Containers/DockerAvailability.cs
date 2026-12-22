namespace SiNan.IntegrationTests.Containers;

/// <summary>
/// Detects once whether a Docker endpoint exists, so that container backed
/// tests are skipped instead of failing on machines without Docker. The
/// detection is deliberately cheap: it only looks for an endpoint, it does not
/// talk to the daemon.
/// </summary>
internal static class DockerAvailability
{
    private static readonly Lazy<bool> Available = new(Detect, LazyThreadSafetyMode.ExecutionAndPublication);

    public static bool IsAvailable => Available.Value;

    private static bool Detect()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOCKER_HOST")))
        {
            return true;
        }

        if (OperatingSystem.IsWindows())
        {
            return File.Exists(@"\\.\pipe\docker_engine");
        }

        return File.Exists("/var/run/docker.sock");
    }
}
