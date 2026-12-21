namespace SiNan.Infrastructure.Options;

/// <summary>
/// Infrastructure switches and connection settings.
/// Every dependency can be disabled so that hosts and tests can run without
/// external services; see docs/project/implementation-plan.md (task 1.3).
/// </summary>
public sealed class InfrastructureOptions
{
    public const string SectionName = "Infrastructure";

    public DatabaseOptions Database { get; set; } = new();

    public RedisOptions Redis { get; set; } = new();

    public OutboxOptions Outbox { get; set; } = new();
}

public sealed class DatabaseOptions
{
    public bool Enabled { get; set; } = true;

    public string ConnectionString { get; set; } = string.Empty;
}

public sealed class RedisOptions
{
    public bool Enabled { get; set; } = true;

    public string ConnectionString { get; set; } = string.Empty;
}

public sealed class OutboxOptions
{
    public bool Enabled { get; set; } = true;

    public int BatchSize { get; set; } = 100;

    public int MaxAttempts { get; set; } = 5;

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);
}
