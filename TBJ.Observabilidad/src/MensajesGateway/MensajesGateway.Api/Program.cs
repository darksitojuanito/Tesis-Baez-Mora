using Confluent.Kafka;
using MensajesGateway.Application;
using MensajesGateway.Domain;
using MensajesGateway.Infrastructure;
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
builder.Services.AddSingleton<IEventPublisher, KafkaEventPublisher>();
builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService(builder.Configuration["OpenTelemetry:ServiceName"] ?? "tbj-mensajes-gateway"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)))
    .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)));
builder.Logging.AddOpenTelemetry(o => { o.IncludeFormattedMessage = true; o.IncludeScopes = true; o.AddOtlpExporter(x => x.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)); });
var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();
app.MapGet("/health", () => Results.Ok(new { service = "MensajesGateway", status = "healthy" }));
app.MapPost("/api/events", async (MobilityEvent ev, IEventPublisher publisher, CancellationToken ct) =>
{
    if (!ev.IsValid())
        return (IResult)Results.BadRequest(new { error = "Evento de movilidad inválido." });
    try
    {
        var delivery = await publisher.PublishAsync(ev, ct);
        return (IResult)Results.Accepted($"/api/events/{ev.EventId}", new { ev.EventId, delivery.Topic, delivery.Partition, delivery.Offset, confirmed = true });
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(StatusCodes.Status499ClientClosedRequest); }
    catch (KafkaException ex) { return Results.Problem("Kafka no confirmó la publicación del evento.", statusCode: StatusCodes.Status503ServiceUnavailable, extensions: new Dictionary<string, object?> { ["reason"] = ex.Error.Reason }); }
}).RequireAuthorization();
app.MapGet("/api/messages/next", (string? topic, IConfiguration cfg, CancellationToken ct) =>
{
    var consumer = new ConsumerBuilder<Ignore, string>(new ConsumerConfig
    {
        BootstrapServers = cfg["Kafka:BootstrapServers"],
        GroupId = "tbj-gateway-inspector",
        AutoOffsetReset = AutoOffsetReset.Latest,
        EnableAutoCommit = false
    }).Build();
    try
    {
        consumer.Subscribe(topic ?? cfg["Kafka:Topic"] ?? "mobility.events.v1");
        var record = consumer.Consume(TimeSpan.FromSeconds(2));
        if (record is null) return (IResult)Results.NoContent();
        return Results.Ok(new { record.Topic, partition = record.Partition.Value, offset = record.Offset.Value, record.Message.Value });
    }
    finally { consumer.Close(); consumer.Dispose(); }
}).RequireAuthorization();
app.Run();

