using Confluent.Kafka;
using MensajesGateway.Application;
using MensajesGateway.Infrastructure;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using OpenTelemetry.Resources;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddOpenApi();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "TBJ Mensajes Gateway API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme { Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT", In = ParameterLocation.Header, Description = "Pega el JWT sin la palabra Bearer." });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] });
});
builder.Services.AddControllers();
var jwt = builder.Configuration.GetSection("Jwt");
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["SigningKey"]!));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o => o.TokenValidationParameters = new TokenValidationParameters
{
    ValidateIssuer = true, ValidIssuer = jwt["Issuer"], ValidateAudience = true, ValidAudience = jwt["Audience"],
    ValidateIssuerSigningKey = true, IssuerSigningKey = signingKey, ValidateLifetime = true
});
builder.Services.AddAuthorization();
builder.Services.AddSingleton<IEventPublisher, KafkaEventPublisher>();
builder.Services.AddSingleton<IngestionActivity>();
builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService(builder.Configuration["OpenTelemetry:ServiceName"] ?? "tbj-mensajes-gateway"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)))
    .WithMetrics(m => m.AddMeter("TBJ.Flujo").AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter((o, reader) =>
    {
        o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!);
        reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds =
            builder.Configuration.GetValue("OpenTelemetry:MetricsIntervalMs", 2000);
    }));
builder.Logging.AddOpenTelemetry(o => { o.IncludeFormattedMessage = true; o.IncludeScopes = true; o.AddOtlpExporter(x => x.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)); });

var app = builder.Build();
app.Lifetime.ApplicationStarted.Register(() => app.Services.GetRequiredService<IEventPublisher>());
app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapOpenApi();
app.MapGet("/health", () => Results.Ok(new { service = "MensajesGateway", status = "healthy" }));
app.MapGet("/api/operations/ingestion", (IngestionActivity activity) => Results.Ok(activity.Snapshot())).RequireAuthorization();
app.MapGet("/api/messages/next", (string? topic, IConfiguration cfg, CancellationToken ct) =>
{
    using var consumer = new ConsumerBuilder<Ignore, string>(new ConsumerConfig
    {
        BootstrapServers = cfg["Kafka:BootstrapServers"], GroupId = "tbj-gateway-inspector",
        AutoOffsetReset = AutoOffsetReset.Latest, EnableAutoCommit = false
    }).Build();
    try
    {
        consumer.Subscribe(topic ?? cfg["Kafka:Topic"] ?? "mobility.events.v1");
        var record = consumer.Consume(TimeSpan.FromSeconds(2));
        return record is null ? (IResult)Results.NoContent() : Results.Ok(new { record.Topic, partition = record.Partition.Value, offset = record.Offset.Value, record.Message.Value });
    }
    finally { consumer.Close(); }
}).RequireAuthorization();
app.Run();
