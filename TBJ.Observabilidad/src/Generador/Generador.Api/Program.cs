using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Generador.Domain;
using OpenTelemetry.Resources;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddOpenApi();
var jwt = builder.Configuration.GetSection("Jwt");
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["SigningKey"]!));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o => o.TokenValidationParameters = new TokenValidationParameters { ValidateIssuer = true, ValidIssuer = jwt["Issuer"], ValidateAudience = true, ValidAudience = jwt["Audience"], ValidateIssuerSigningKey = true, IssuerSigningKey = signingKey, ValidateLifetime = true });
builder.Services.AddAuthorization();
builder.Services.AddHttpClient("gateway", client => client.BaseAddress = new Uri(builder.Configuration["Gateway:BaseUrl"]!));
builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService(builder.Configuration["OpenTelemetry:ServiceName"] ?? "tbj-generador"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddSource("TBJ.Generador").AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)))
    .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddRuntimeInstrumentation().AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)));
builder.Logging.AddOpenTelemetry(o => { o.IncludeFormattedMessage = true; o.IncludeScopes = true; o.AddOtlpExporter(x => x.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)); });
var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();
app.MapGet("/health", () => Results.Ok(new { service = "Generador", status = "healthy" }));
app.MapPost("/api/simulations", async ([FromHeader(Name = "X-Event-Count")] int? headerCount, [FromHeader(Name = "X-Concurrency")] int? headerConcurrency, [FromHeader(Name = "X-Interval-Ms")] int? headerInterval, SimulationRequest request, IHttpClientFactory clients, IConfiguration config, HttpContext http, CancellationToken ct) =>
{
    var count = headerCount ?? request.Count;
    var concurrency = headerConcurrency ?? request.Concurrency;
    var intervalMs = Math.Clamp(headerInterval ?? request.IntervalMs ?? config.GetValue("Simulation:DefaultIntervalMs", 500), 0, 60000);
    var maxEvents = config.GetValue("Simulation:MaxEventsPerRequest", 10000);
    var maxConcurrency = config.GetValue("Simulation:MaxConcurrentTasks", 100);
    if (count is < 1 || count > maxEvents || concurrency is < 1 || concurrency > maxConcurrency || request.DeviceCount < 1 || !double.IsFinite(request.MaxSpeedKph) || request.MaxSpeedKph <= 0)
        return (IResult)Results.BadRequest(new { error = $"Count debe ser 1..{maxEvents}, Concurrency 1..{maxConcurrency}, DeviceCount positivo y MaxSpeedKph mayor que cero." });
    if (request.MinLatitude < -90 || request.MaxLatitude > 90 || request.MinLatitude >= request.MaxLatitude || request.MinLongitude < -180 || request.MaxLongitude > 180 || request.MinLongitude >= request.MaxLongitude)
        return (IResult)Results.BadRequest(new { error = "El rango geográfico no es válido." });
    using var activity = new ActivitySource("TBJ.Generador").StartActivity("generate-mobility-events");
    var client = clients.CreateClient("gateway");
    if (AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization.FirstOrDefault(), out var authorization))
        client.DefaultRequestHeaders.Authorization = authorization;
    using var gate = new SemaphoreSlim(concurrency);
    var results = await Task.WhenAll(Enumerable.Range(0, count).Select(async i =>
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
            if (intervalMs > 0) await Task.Delay(intervalMs, ct);
            return true;
        }
        finally { gate.Release(); }
    }));
    return (IResult)Results.Accepted(value: new { requested = count, accepted = results.Count(x => x), concurrency, intervalMs, routeId = request.RouteId });
}).RequireAuthorization();
app.Run();

record SimulationRequest(int Count = 100, int Concurrency = 10, int DeviceCount = 10, string DevicePrefix = "gps-", string RouteId = "ruta-demo", double MinLatitude = -0.25, double MaxLatitude = -0.15, double MinLongitude = -78.55, double MaxLongitude = -78.45, double MaxSpeedKph = 80, string[]? ZoneNames = null, int? IntervalMs = null)
{
    public string[] Zones => ZoneNames is { Length: > 0 } ? ZoneNames : ["Centro", "Norte", "Sur"];
}
