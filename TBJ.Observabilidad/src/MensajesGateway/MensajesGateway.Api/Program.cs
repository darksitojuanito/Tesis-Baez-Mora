using Confluent.Kafka;
using OpenTelemetry.Resources;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.AddSingleton<IProducer<Null, string>>(sp =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    return new ProducerBuilder<Null, string>(new ProducerConfig { BootstrapServers = cfg["Kafka:BootstrapServers"] }).Build();
});
builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService(builder.Configuration["OpenTelemetry:ServiceName"] ?? "tbj-mensajes-gateway"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)))
    .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)));
var app = builder.Build();
app.MapOpenApi();
app.MapGet("/health", () => Results.Ok(new { service = "MensajesGateway", status = "healthy" }));
app.MapPost("/api/events", async (MobilityEvent ev, IProducer<Null, string> producer, IConfiguration cfg, CancellationToken ct) =>
{
    if (ev.EventId == Guid.Empty || string.IsNullOrWhiteSpace(ev.DeviceId) || ev.Latitude is < -90 or > 90 || ev.Longitude is < -180 or > 180 || ev.SpeedKph < 0)
        return Results.BadRequest(new { error = "Evento de movilidad inválido." });
    var topic = cfg["Kafka:Topic"] ?? "mobility.events.v1";
    var delivery = await producer.ProduceAsync(topic, new Message<Null, string> { Value = System.Text.Json.JsonSerializer.Serialize(ev) }, ct);
    return Results.Accepted($"/api/events/{ev.EventId}", new { ev.EventId, topic = delivery.Topic, partition = delivery.Partition.Value, offset = delivery.Offset.Value });
});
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
        return record is null ? Results.NoContent() : Results.Ok(new { record.Topic, partition = record.Partition.Value, offset = record.Offset.Value, record.Message.Value });
    }
    finally { consumer.Close(); consumer.Dispose(); }
});
app.Run();

record MobilityEvent(Guid EventId, string DeviceId, string RouteId, DateTimeOffset OccurredAt, double Latitude, double Longitude, double SpeedKph, string Zone);
