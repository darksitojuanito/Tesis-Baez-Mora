using Npgsql;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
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
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(builder.Configuration.GetConnectionString("Postgres")!));
foreach (var signal in new[] { "Prometheus", "Tempo", "Loki" })
{
    var key = signal + "Url";
    builder.Services.AddHttpClient(signal.ToLowerInvariant(), client => client.BaseAddress = new Uri(builder.Configuration[$"Observability:{key}"]!));
}
builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService(builder.Configuration["OpenTelemetry:ServiceName"] ?? "tbj-graficador"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)))
    .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)));
builder.Logging.AddOpenTelemetry(o => { o.IncludeFormattedMessage = true; o.IncludeScopes = true; o.AddOtlpExporter(x => x.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)); });
var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();
app.MapGet("/health", () => Results.Ok(new { service = "Graficador", status = "healthy" }));
app.MapGet("/api/geo/events", async (NpgsqlDataSource db, int? limit, CancellationToken ct) =>
{
    var events = new List<object>();
    await using var cmd = db.CreateCommand("SELECT event_id, device_id, route_id, occurred_at, latitude, longitude, speed_kph, zone FROM mobility_events ORDER BY occurred_at DESC LIMIT @limit");
    cmd.Parameters.AddWithValue("limit", Math.Clamp(limit ?? 500, 1, 5000));
    await using var reader = await cmd.ExecuteReaderAsync(ct);
    while (await reader.ReadAsync(ct)) events.Add(new { eventId = reader.GetGuid(0), deviceId = reader.GetString(1), routeId = reader.GetString(2), occurredAt = reader.GetDateTime(3), latitude = reader.GetDouble(4), longitude = reader.GetDouble(5), speedKph = reader.GetDouble(6), zone = reader.GetString(7) });
    return Results.Ok(events);
}).RequireAuthorization();
app.MapGet("/api/observability/prometheus", async (IHttpClientFactory clients, CancellationToken ct) => await Proxy(clients.CreateClient("prometheus"), "/api/v1/query?query=up", ct)).RequireAuthorization();
app.MapGet("/api/observability/tempo", async (IHttpClientFactory clients, CancellationToken ct) => await Proxy(clients.CreateClient("tempo"), "/api/search?limit=20", ct)).RequireAuthorization();
app.MapGet("/api/observability/loki", async (IHttpClientFactory clients, CancellationToken ct) => await Proxy(clients.CreateClient("loki"), "/loki/api/v1/query?query=%7Bservice_name%3D~%22tbj.*%22%7D", ct)).RequireAuthorization();
app.Run();

static async Task<IResult> Proxy(HttpClient client, string path, CancellationToken ct)
{
    try
    {
        using var response = await client.GetAsync(path, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        return Results.Content(body, "application/json", statusCode: (int)response.StatusCode);
    }
    catch (HttpRequestException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable); }
}
