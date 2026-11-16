namespace MensajesGateway.Domain;

public sealed record MobilityEvent(Guid EventId, string DeviceId, string RouteId, DateTimeOffset OccurredAt,
    double Latitude, double Longitude, double SpeedKph, string Zone)
{
    public bool IsValid() => EventId != Guid.Empty && !string.IsNullOrWhiteSpace(DeviceId)
        && !string.IsNullOrWhiteSpace(RouteId) && !string.IsNullOrWhiteSpace(Zone)
        && Latitude is >= -90 and <= 90
        && Longitude is >= -180 and <= 180 && double.IsFinite(SpeedKph) && SpeedKph >= 0;
}
