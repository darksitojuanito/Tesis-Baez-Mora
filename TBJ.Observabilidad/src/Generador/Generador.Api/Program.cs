using System.Diagnostics;
using System.Net.Http.Json;
using OpenTelemetry.Resources;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.AddHttpClient("gateway", client => client.BaseAddress = new Uri(builder.Configuration["Gateway:BaseUrl"]!));
builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService(builder.Configuration["OpenTelemetry:ServiceName"] ?? "tbj-generador"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddSource("TBJ.Generador").AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)))
    .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddRuntimeInstrumentation().AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)));
var app = builder.Build();
app.MapOpenApi();
app.MapGet("/health", () => Results.Ok(new { service = "Generador", status = "healthy" }));
app.MapPost("/api/simulations", async (SimulationRequest request, IHttpClientFactory clients, IConfiguration config, CancellationToken ct) =>
{
    var maxEvents = config.GetValue("Simulation:MaxEventsPerRequest", 10000);
    var maxConcurrency = config.GetValue("Simulation:MaxConcurrentTasks", 100);
    if (request.Count is < 1 || request.Count > maxEvents || request.Concurrency is < 1 || request.Concurrency > maxConcurrency)
        return Results.BadRequest(new { error = $"Count debe ser 1..{maxEvents} y Concurrency 1..{maxConcurrency}." });
    if (request.MinLatitude < -90 || request.MaxLatitude > 90 || request.MinLatitude >= request.MaxLatitude || request.MinLongitude < -180 || request.MaxLongitude > 180 || request.MinLongitude >= request.MaxLongitude)
        return Results.BadRequest(new { error = "El rango geográfico no es válido." });
    using var activity = new ActivitySource("TBJ.Generador").StartActivity("generate-mobility-events");
    var client = clients.CreateClient("gateway");
    using var gate = new SemaphoreSlim(request.Concurrency);
    var results = await Task.WhenAll(Enumerable.Range(0, request.Count).Select(async i =>
    {
        await gate.WaitAsync(ct);
        try
        {
            var ev = new MobilityEvent(Guid.NewGuid(), request.DevicePrefix + (i % Math.Max(1, request.DeviceCount)), request.RouteId,
                DateTimeOffset.UtcNow, Random.Shared.NextDouble() * (request.MaxLatitude-request.MinLatitude)+request.MinLatitude,
                Random.Shared.NextDouble() * (request.MaxLongitude-request.MinLongitude)+request.MinLongitude,
                Random.Shared.NextDouble() * request.MaxSpeedKph, request.Zones[Random.Shared.Next(request.Zones.Length)]);
            using var response = await client.PostAsJsonAsync("/api/events", ev, ct);
            response.EnsureSuccessStatusCode();
            return true;
        }
        finally { gate.Release(); }
    }));
    return Results.Accepted(value: new { requested = request.Count, accepted = results.Count(x => x), routeId = request.RouteId });
});
app.Run();

record SimulationRequest(int Count = 100, int Concurrency = 10, int DeviceCount = 10, string DevicePrefix = "gps-", string RouteId = "ruta-demo", double MinLatitude = -0.25, double MaxLatitude = -0.15, double MinLongitude = -78.55, double MaxLongitude = -78.45, double MaxSpeedKph = 80, string[]? ZoneNames = null)
{
    public string[] Zones => ZoneNames is { Length: > 0 } ? ZoneNames : ["Centro", "Norte", "Sur"];
}
record MobilityEvent(Guid EventId, string DeviceId, string RouteId, DateTimeOffset OccurredAt, double Latitude, double Longitude, double SpeedKph, string Zone);
