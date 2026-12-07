namespace MensajesGateway.Domain;

public sealed record MobilityEvent(Guid EventId, string DeviceId, string RouteId, DateTimeOffset OccurredAt,
    double Latitude, double Longitude, double SpeedKph, string Zone, Guid? SimulationId = null, string Source = "generator",
    string? FirstName = null, string? LastName = null, string? IpAddress = null, string? DeviceType = "mobile", DateTimeOffset? ReceivedAt = null, bool? NameProtected = null, bool? IpProtected = null)
{
    public bool IsValid() => EventId != Guid.Empty && !string.IsNullOrWhiteSpace(DeviceId)
        && !string.IsNullOrWhiteSpace(RouteId) && !string.IsNullOrWhiteSpace(Zone)
        && Latitude is >= -90 and <= 90
        && Longitude is >= -180 and <= 180 && double.IsFinite(SpeedKph) && SpeedKph >= 0
        && !string.IsNullOrWhiteSpace(Source) && (DeviceType is null || new[] { "mobile", "ipad" }.Contains(DeviceType, StringComparer.OrdinalIgnoreCase));
}
