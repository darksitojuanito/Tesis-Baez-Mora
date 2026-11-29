namespace Generador.Application.Dtos;

public sealed record SimulationRequestDto(int Count = 100, int Concurrency = 10, int DeviceCount = 10,
    string DevicePrefix = "gps-", string RouteId = "ruta-demo", double MinLatitude = -0.25,
    double MaxLatitude = -0.15, double MinLongitude = -78.55, double MaxLongitude = -78.45,
    double MaxSpeedKph = 80, string[]? ZoneNames = null, int? IntervalMs = null, string Name = "TBJ simulation",
    bool IncludeFirstName = true, bool IncludeLastName = true, bool IncludeIp = true, bool IncludeCoordinates = true, bool IncludeDeviceType = true,
    bool AnonymizeName = true, bool AnonymizeIp = true)
{
    public string[] Zones => ZoneNames is { Length: > 0 } ? ZoneNames : ["Centro", "Norte", "Sur"];
}

public sealed record SimulationResponseDto(Guid SimulationId, int Requested, int Accepted, int Concurrency,
    int IntervalMs, string RouteId);
