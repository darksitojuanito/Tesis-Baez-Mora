using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Generador.Application.Dtos;
using Generador.Application.Ports;
using Generador.Domain;
using Npgsql;
using Microsoft.Extensions.Configuration;
using System.Net.Http;

namespace Generador.Infrastructure;

public sealed class SimulationService(IHttpClientFactory clients, NpgsqlDataSource db, IConfiguration configuration) : ISimulationService
{
    public async Task<SimulationResponseDto> RunAsync(SimulationRequestDto request, int? headerCount, int? headerConcurrency,
        int? headerInterval, string? authorization, CancellationToken cancellationToken)
    {
        var count = headerCount ?? request.Count;
        var concurrency = headerConcurrency ?? request.Concurrency;
        var intervalMs = Math.Clamp(headerInterval ?? request.IntervalMs ?? configuration.GetValue("Simulation:DefaultIntervalMs", 500), 0, 60000);
        var maxEvents = configuration.GetValue("Simulation:MaxEventsPerRequest", 10000);
        var maxConcurrency = configuration.GetValue("Simulation:MaxConcurrentTasks", 100);
        if (count is < 1 || count > maxEvents || concurrency is < 1 || concurrency > maxConcurrency || request.DeviceCount < 1 || !double.IsFinite(request.MaxSpeedKph) || request.MaxSpeedKph <= 0)
            throw new ArgumentException($"Count debe ser 1..{maxEvents}, Concurrency 1..{maxConcurrency}, DeviceCount positivo y MaxSpeedKph mayor que cero.");
        if (request.MinLatitude < -90 || request.MaxLatitude > 90 || request.MinLatitude >= request.MaxLatitude || request.MinLongitude < -180 || request.MaxLongitude > 180 || request.MinLongitude >= request.MaxLongitude)
            throw new ArgumentException("El rango geografico no es valido.");

        var simulationId = Guid.NewGuid();
        await using (var run = db.CreateCommand("""
            INSERT INTO simulation.runs(simulation_id, name, requested_count, concurrency, interval_ms, bounds, status, started_at)
            VALUES (@id, @name, @count, @concurrency, @interval, @bounds::jsonb, 'running', now())
            """))
        {
            run.Parameters.AddWithValue("id", simulationId);
            run.Parameters.AddWithValue("name", request.Name);
            run.Parameters.AddWithValue("count", count);
            run.Parameters.AddWithValue("concurrency", concurrency);
            run.Parameters.AddWithValue("interval", intervalMs);
            run.Parameters.AddWithValue("bounds", JsonSerializer.Serialize(new { request.MinLatitude, request.MaxLatitude, request.MinLongitude, request.MaxLongitude }));
            await run.ExecuteNonQueryAsync(cancellationToken);
        }

        var client = clients.CreateClient("gateway");
        if (AuthenticationHeaderValue.TryParse(authorization, out var bearer)) client.DefaultRequestHeaders.Authorization = bearer;
        using var gate = new SemaphoreSlim(concurrency);
        try
        {
            using var activity = new ActivitySource("TBJ.Generador").StartActivity("generate-mobility-events");
            var results = await Task.WhenAll(Enumerable.Range(0, count).Select(async i =>
            {
                await gate.WaitAsync(cancellationToken);
                try
                {
                    var item = new MobilityEvent(Guid.NewGuid(), request.DevicePrefix + (i % Math.Max(1, request.DeviceCount)), request.RouteId,
                        DateTimeOffset.UtcNow, Random.Shared.NextDouble() * (request.MaxLatitude - request.MinLatitude) + request.MinLatitude,
                        Random.Shared.NextDouble() * (request.MaxLongitude - request.MinLongitude) + request.MinLongitude,
                        Random.Shared.NextDouble() * request.MaxSpeedKph, request.Zones[Random.Shared.Next(request.Zones.Length)], simulationId,
                        "generator", request.IncludeFirstName ? FirstNames[Random.Shared.Next(FirstNames.Length)] : null,
                        request.IncludeLastName ? LastNames[Random.Shared.Next(LastNames.Length)] : null,
                        request.IncludeIp ? $"192.0.2.{Random.Shared.Next(1, 255)}" : null,
                        request.IncludeDeviceType ? (Random.Shared.Next(2) == 0 ? "mobile" : "ipad") : null,
                        request.AnonymizeName, request.AnonymizeIp);
                    using var response = await client.PostAsJsonAsync("/api/events", item, cancellationToken);
                    if (intervalMs > 0) await Task.Delay(intervalMs, cancellationToken);
                    return response.IsSuccessStatusCode;
                }
                catch (HttpRequestException) { return false; }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return false; }
                finally { gate.Release(); }
            }));
            var accepted = results.Count(ok => ok);
            await UpdateStatusAsync(simulationId, accepted == count ? "completed" : "failed",
                accepted == count ? null : $"{accepted}/{count} publicaciones confirmadas", cancellationToken);
            return new SimulationResponseDto(simulationId, count, accepted, concurrency, intervalMs, request.RouteId);
        }
        catch (Exception ex)
        {
            await UpdateStatusAsync(simulationId, "failed", ex.Message[..Math.Min(ex.Message.Length, 2000)], CancellationToken.None);
            throw;
        }
    }

    private static readonly string[] FirstNames = ["Ana", "Luis", "Mia", "Carlos", "Sofia", "Mateo"];
    private static readonly string[] LastNames = ["Baez", "Mora", "Vega", "Lopez", "Torres", "Rojas"];

    private async Task UpdateStatusAsync(Guid id, string status, string? error, CancellationToken cancellationToken)
    {
        await using var command = db.CreateCommand("UPDATE simulation.runs SET status = @status, finished_at = now(), error_message = @error WHERE simulation_id = @id");
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("error", (object?)error ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
