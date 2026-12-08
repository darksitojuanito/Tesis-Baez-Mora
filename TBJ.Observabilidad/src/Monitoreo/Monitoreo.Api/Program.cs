using Monitoreo.Infrastructure;
using Monitoreo.Application;
using Monitoreo.Application.Ports;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Npgsql;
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
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "TBJ Monitoreo API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme { Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT", In = ParameterLocation.Header, Description = "Pega el JWT sin la palabra Bearer." });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] });
});
builder.Services.AddControllers();
var jwt = builder.Configuration.GetSection("Jwt");
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["SigningKey"]!));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o => o.TokenValidationParameters = new TokenValidationParameters { ValidateIssuer = true, ValidIssuer = jwt["Issuer"], ValidateAudience = true, ValidAudience = jwt["Audience"], ValidateIssuerSigningKey = true, IssuerSigningKey = signingKey, ValidateLifetime = true });
builder.Services.AddAuthorization();
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(builder.Configuration.GetConnectionString("Postgres")!));
builder.Services.AddScoped<IAlertService, AlertService>();
builder.Services.AddScoped<IAlertRepository, PostgresAlertRepository>();
builder.Services.AddSingleton<KafkaTelemetryWorker>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<KafkaTelemetryWorker>());
builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService(builder.Configuration["OpenTelemetry:ServiceName"] ?? "tbj-monitoreo"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)))
    .WithMetrics(m => m.AddMeter("TBJ.Flujo").AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter((o, reader) =>
    {
        o.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!);
        reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds =
            builder.Configuration.GetValue("OpenTelemetry:MetricsIntervalMs", 2000);
    }));
builder.Logging.AddOpenTelemetry(o => { o.IncludeFormattedMessage = true; o.IncludeScopes = true; o.AddOtlpExporter(x => x.Endpoint = new Uri(builder.Configuration["OpenTelemetry:OtlpEndpoint"]!)); });
var app = builder.Build();
app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapOpenApi();
app.MapGet("/health", () => Results.Ok(new { service = "Monitoreo", status = "healthy" }));
app.MapGet("/api/operations/persistence", async (NpgsqlDataSource dataSource, KafkaTelemetryWorker worker, CancellationToken cancellationToken) =>
{
    try
    {
        if (cancellationToken.IsCancellationRequested)
            return (IResult)Results.StatusCode(StatusCodes.Status499ClientClosedRequest);

        // One snapshot for both the overall totals and the per-source breakdown.
        await using var command = dataSource.CreateCommand("""
            SELECT source, count(*), max(inserted_at)
            FROM telemetry.mobility_events
            GROUP BY source ORDER BY source
            """);
        long persistedCountTotal = 0;
        DateTimeOffset? lastPersistedAtUtc = null;
        var bySource = new List<object>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var count = reader.GetInt64(1);
            var latest = reader.GetFieldValue<DateTimeOffset>(2);
            persistedCountTotal += count;
            if (lastPersistedAtUtc is null || latest > lastPersistedAtUtc)
                lastPersistedAtUtc = latest;
            bySource.Add(new { source = reader.GetString(0), persistedCount = count, lastPersistedAtUtc = latest });
        }

        return (IResult)Results.Ok(new
        {
            worker.ConsumerRunning,
            worker.KafkaConnected,
            worker.LastConsumedAtUtc,
            worker.PersistedSinceStart,
            databaseReachable = true,
            persistedCountTotal,
            lastPersistedAtUtc,
            bySource
        });
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        return (IResult)Results.StatusCode(StatusCodes.Status499ClientClosedRequest);
    }
    catch (NpgsqlException ex)
    {
        app.Logger.LogWarning(ex, "No se pudieron consultar las estadísticas de persistencia");
        return (IResult)Results.Ok(new
        {
            worker.ConsumerRunning,
            worker.KafkaConnected,
            worker.LastConsumedAtUtc,
            worker.PersistedSinceStart,
            databaseReachable = false,
            persistedCountTotal = (long?)null,
            lastPersistedAtUtc = (DateTimeOffset?)null,
            bySource = Array.Empty<object>()
        });
    }
}).RequireAuthorization();
app.Run();
