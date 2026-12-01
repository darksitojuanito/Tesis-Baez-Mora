namespace Graficador.Application.Dtos;

public sealed record GeoEventDto(Guid EventId, string DeviceId, string RouteId, DateTimeOffset OccurredAt,
    double Latitude, double Longitude, double SpeedKph, string Zone, string? FirstName, string? LastName,
    string? IpAddress, string? DeviceType, string Source);
