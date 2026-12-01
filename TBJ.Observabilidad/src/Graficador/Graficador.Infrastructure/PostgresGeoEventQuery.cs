using Graficador.Application.Dtos;
using Graficador.Application.Ports;
using Npgsql;

namespace Graficador.Infrastructure;

public sealed class PostgresGeoEventQuery(NpgsqlDataSource dataSource) : IGeoEventQuery
{
    public async Task<IReadOnlyList<GeoEventDto>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        var result = new List<GeoEventDto>();
        await using var command = dataSource.CreateCommand("""
            SELECT event_id, device_id, route_id, occurred_at, latitude, longitude, speed_kph, zone,
                   first_name, last_name, ip_address, device_type, source
            FROM reporting.v_latest_mobility_events ORDER BY occurred_at DESC LIMIT @limit
            """);
        command.Parameters.AddWithValue("limit", Math.Clamp(limit, 1, 5000));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            result.Add(new GeoEventDto(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3),
                reader.GetDouble(4), reader.GetDouble(5), reader.GetDouble(6), reader.GetString(7),
                reader.IsDBNull(8) ? null : reader.GetString(8), reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.IsDBNull(10) ? null : reader.GetString(10), reader.IsDBNull(11) ? null : reader.GetString(11), reader.GetString(12)));
        return result;
    }
}
