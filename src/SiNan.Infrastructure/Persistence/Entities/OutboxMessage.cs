using SiNan.Shared.Events;

namespace SiNan.Infrastructure.Persistence.Entities;

public enum OutboxStatus
{
    Pending = 0,
    Processed = 1,
    Failed = 2
}

/// <summary>
/// Transactional outbox row. Events are written in the same transaction as the
/// owning state change and dispatched at least once afterwards.
/// </summary>
public sealed class OutboxMessage
{
    private OutboxMessage()
    {
    }

    public long Id { get; private set; }

    public string EventId { get; private set; } = string.Empty;

    public string EventType { get; private set; } = string.Empty;

    public string Namespace { get; private set; } = string.Empty;

    public string ResourceId { get; private set; } = string.Empty;

    public long Version { get; private set; }

    public DateTimeOffset Timestamp { get; private set; }

    public string Source { get; private set; } = string.Empty;

    public string? CorrelationId { get; private set; }

    public string Payload { get; private set; } = string.Empty;

    public OutboxStatus Status { get; private set; } = OutboxStatus.Pending;

    public int Attempts { get; private set; }

    public DateTimeOffset? NextAttemptAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static OutboxMessage Create(SiNanEvent integrationEvent, DateTimeOffset now) => new()
    {
        EventId = integrationEvent.EventId,
        EventType = integrationEvent.EventType,
        Namespace = integrationEvent.Namespace,
        ResourceId = integrationEvent.ResourceId,
        Version = integrationEvent.Version,
        Timestamp = integrationEvent.Timestamp,
        Source = integrationEvent.Source,
        CorrelationId = integrationEvent.CorrelationId,
        Payload = integrationEvent.Payload,
        Status = OutboxStatus.Pending,
        CreatedAt = now
    };

    public SiNanEvent ToIntegrationEvent() => new(
        EventId,
        EventType,
        Namespace,
        ResourceId,
        Version,
        Timestamp,
        Source,
        CorrelationId,
        Payload);

    public void MarkProcessed(DateTimeOffset now)
    {
        Status = OutboxStatus.Processed;
        ProcessedAt = now;
        NextAttemptAt = null;
        LastError = null;
    }

    public void MarkFailedAttempt(string error, DateTimeOffset now, int maxAttempts, TimeSpan retryDelay)
    {
        Attempts++;
        LastError = error;

        if (Attempts >= maxAttempts)
        {
            Status = OutboxStatus.Failed;
            NextAttemptAt = null;
            return;
        }

        NextAttemptAt = now + retryDelay;
    }
}
