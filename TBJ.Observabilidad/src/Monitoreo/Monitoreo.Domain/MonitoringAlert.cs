namespace Monitoreo.Domain;

public sealed class MonitoringAlert
{
    public Guid AlertId { get; init; }
    public Guid? EventId { get; init; }
    public required string Severity { get; init; }
    public required string Code { get; init; }
    public required string Message { get; init; }
    public string? Zone { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public DateTimeOffset? AcknowledgedAt { get; private set; }
    public string? AcknowledgedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; init; }

    public void Acknowledge(string username, DateTimeOffset at)
    {
        AcknowledgedAt ??= at;
        AcknowledgedBy ??= username;
    }
}
