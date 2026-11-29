namespace Monitoreo.Application.Dtos;

public sealed record AlertDto(Guid AlertId, Guid? EventId, string Severity, string Code, string Message,
    string? Zone, DateTimeOffset OccurredAt, DateTimeOffset? AcknowledgedAt, string? AcknowledgedBy);
