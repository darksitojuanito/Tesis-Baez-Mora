namespace MensajesGateway.Application.Dtos;

public sealed record PublishMobilityEventRequest(Guid EventId, string DeviceId, string RouteId, DateTimeOffset OccurredAt,
    double Latitude, double Longitude, double SpeedKph, string Zone, Guid? SimulationId = null, string Source = "generator",
    string? FirstName = null, string? LastName = null, string? IpAddress = null, string? DeviceType = "mobile",
    bool AnonymizeName = true, bool AnonymizeIp = true);
