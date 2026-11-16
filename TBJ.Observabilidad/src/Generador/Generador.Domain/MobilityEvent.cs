namespace Generador.Domain;

public sealed record MobilityEvent(Guid EventId, string DeviceId, string RouteId, DateTimeOffset OccurredAt,
    double Latitude, double Longitude, double SpeedKph, string Zone);
