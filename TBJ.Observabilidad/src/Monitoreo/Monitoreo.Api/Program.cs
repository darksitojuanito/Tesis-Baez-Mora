using Monitoreo.Infrastructure;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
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
builder.Services.AddHostedService<KafkaTelemetryWorker>();
builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService(builder.Configuration["OpenTelemetry:ServiceName"] ?? "tbj-monitoreo"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)))
    .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)));
builder.Logging.AddOpenTelemetry(o => { o.IncludeFormattedMessage = true; o.IncludeScopes = true; o.AddOtlpExporter(x => x.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)); });
var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();
app.MapGet("/health", () => Results.Ok(new { service = "Monitoreo", status = "healthy" }));
app.MapGet("/api/alerts", async (NpgsqlDataSource db, int? limit, CancellationToken ct) =>
{
    var rows = new List<object>();
    await using var cmd = db.CreateCommand("SELECT alert_id, event_id, severity, code, message, zone, occurred_at, acknowledged FROM monitoring_alerts ORDER BY occurred_at DESC LIMIT @limit");
    cmd.Parameters.AddWithValue("limit", Math.Clamp(limit ?? 100, 1, 500));
    await using var reader = await cmd.ExecuteReaderAsync(ct);
    while (await reader.ReadAsync(ct)) rows.Add(new { alertId = reader.GetGuid(0), eventId = reader.IsDBNull(1) ? (Guid?)null : reader.GetGuid(1), severity = reader.GetString(2), code = reader.GetString(3), message = reader.GetString(4), zone = reader.IsDBNull(5) ? null : reader.GetString(5), occurredAt = reader.GetDateTime(6), acknowledged = reader.GetBoolean(7) });
    return Results.Ok(rows);
}).RequireAuthorization();
app.MapPost("/api/alerts/{id:guid}/acknowledge", async (Guid id, NpgsqlDataSource db, CancellationToken ct) =>
{
    await using var cmd = db.CreateCommand("UPDATE monitoring_alerts SET acknowledged = true WHERE alert_id = @id");
    cmd.Parameters.AddWithValue("id", id);
    if (await cmd.ExecuteNonQueryAsync(ct) == 0) return (IResult)Results.NotFound();
    return Results.NoContent();
}).RequireAuthorization();
app.Run();
