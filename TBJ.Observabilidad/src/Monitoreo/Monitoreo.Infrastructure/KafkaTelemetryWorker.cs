using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Monitoreo.Domain;
using Monitoreo.Application;

namespace Monitoreo.Infrastructure;

public sealed class KafkaTelemetryWorker(IConfiguration configuration, NpgsqlDataSource dataSource, ILogger<KafkaTelemetryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var kafka = configuration.GetSection("Kafka");
                using var consumer = new ConsumerBuilder<Ignore, string>(new ConsumerConfig { BootstrapServers = kafka["BootstrapServers"], GroupId = kafka["ConsumerGroup"] ?? "tbj-monitoring-v1", AutoOffsetReset = AutoOffsetReset.Earliest, EnableAutoCommit = false }).Build();
                consumer.Subscribe(kafka["Topic"] ?? "mobility.events.v1");
                while (!stoppingToken.IsCancellationRequested)
                {
                    ConsumeResult<Ignore, string>? consumed = null;
                    try
                    {
                        consumed = consumer.Consume(stoppingToken);
                        var item = JsonSerializer.Deserialize<MobilityEvent>(consumed.Message.Value);
                        if (item is not null && item.IsValid()) { await PersistAsync(item, stoppingToken); consumer.Commit(consumed); }
                        else { logger.LogWarning("Discarded malformed mobility event at {TopicPartitionOffset}", consumed.TopicPartitionOffset); consumer.Commit(consumed); }
                    }
                    catch (ConsumeException ex) { logger.LogError(ex, "Kafka consume failure"); }
                    catch (JsonException ex)
                    {
                        logger.LogWarning(ex, "Invalid event JSON; skipping poison message");
                        if (consumed is not null) consumer.Commit(consumed);
                    }
                    catch (NpgsqlException ex) { logger.LogError(ex, "PostGIS write failed; Kafka offset will be retried"); await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken); }
                }
                consumer.Close();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Monitoring Kafka worker unavailable; retrying in 5 seconds"); await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
        }
    }

    private async Task PersistAsync(MobilityEvent item, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await using var insert = new NpgsqlCommand("""
            INSERT INTO telemetry.mobility_events(event_id, simulation_id, device_id, route_id, occurred_at, latitude, longitude, speed_kph, zone, first_name, last_name, ip_address, device_type, source, payload)
            VALUES (@id, @simulation, @device, @route, @at, @lat, @lon, @speed, @zone, @first, @last, @ip, @deviceType, @source, @payload::jsonb)
            ON CONFLICT (event_id) DO NOTHING
            """, conn, tx);
        insert.Parameters.AddWithValue("id", item.EventId); insert.Parameters.AddWithValue("simulation", (object?)item.SimulationId ?? DBNull.Value); insert.Parameters.AddWithValue("device", item.DeviceId);
        insert.Parameters.AddWithValue("route", item.RouteId); insert.Parameters.AddWithValue("at", item.OccurredAt);
        insert.Parameters.AddWithValue("lat", item.Latitude); insert.Parameters.AddWithValue("lon", item.Longitude);
        insert.Parameters.AddWithValue("speed", item.SpeedKph); insert.Parameters.AddWithValue("zone", item.Zone); insert.Parameters.AddWithValue("source", item.Source);
        insert.Parameters.AddWithValue("payload", JsonSerializer.Serialize(item));
        insert.Parameters.AddWithValue("first", (object?)item.FirstName ?? DBNull.Value);
        insert.Parameters.AddWithValue("last", (object?)item.LastName ?? DBNull.Value);
        insert.Parameters.AddWithValue("ip", (object?)item.IpAddress ?? DBNull.Value);
        insert.Parameters.AddWithValue("deviceType", (object?)item.DeviceType ?? DBNull.Value);
        var inserted = await insert.ExecuteNonQueryAsync(ct);
        if (inserted == 0)
        {
            await tx.CommitAsync(ct);
            return;
        }
        var warning = configuration.GetValue("Monitoring:SpeedWarningKph", 70d);
        var critical = configuration.GetValue("Monitoring:SpeedCriticalKph", 100d);
        var severity = SpeedAlertRules.Classify(item.SpeedKph, warning, critical);
        if (severity is not null)
        {
            await using var alert = new NpgsqlCommand("""
                INSERT INTO monitoring.alerts(event_id, severity, code, message, zone, occurred_at)
                VALUES (@id, @severity, 'SPEED_THRESHOLD', @message, @zone, @at)
                ON CONFLICT (event_id, code) DO NOTHING
                """, conn, tx);
            alert.Parameters.AddWithValue("id", item.EventId); alert.Parameters.AddWithValue("severity", severity);
            alert.Parameters.AddWithValue("message", $"Device {item.DeviceId} speed {item.SpeedKph:F1} km/h");
            alert.Parameters.AddWithValue("zone", item.Zone); alert.Parameters.AddWithValue("at", item.OccurredAt);
            await alert.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
    }

}
