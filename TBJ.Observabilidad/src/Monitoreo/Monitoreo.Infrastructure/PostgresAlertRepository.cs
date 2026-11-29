using Monitoreo.Application.Dtos;
using Monitoreo.Application.Ports;
using Npgsql;

namespace Monitoreo.Infrastructure;

public sealed class PostgresAlertRepository(NpgsqlDataSource dataSource) : IAlertRepository
{
    public async Task<IReadOnlyList<AlertDto>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        var result = new List<AlertDto>();
        await using var command = dataSource.CreateCommand("""
            SELECT alert_id, event_id, severity, code, message, zone, occurred_at, acknowledged_at, acknowledged_by
            FROM monitoring.alerts ORDER BY occurred_at DESC LIMIT @limit
            """);
        command.Parameters.AddWithValue("limit", limit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new AlertDto(reader.GetGuid(0), reader.IsDBNull(1) ? null : reader.GetGuid(1), reader.GetString(2),
                reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetFieldValue<DateTimeOffset>(6), reader.IsDBNull(7) ? null : reader.GetFieldValue<DateTimeOffset>(7),
                reader.IsDBNull(8) ? null : reader.GetString(8)));
        }
        return result;
    }

    public async Task<bool> AcknowledgeAsync(Guid alertId, string username, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            UPDATE monitoring.alerts
            SET acknowledged_at = COALESCE(acknowledged_at, now()), acknowledged_by = COALESCE(acknowledged_by, @by)
            WHERE alert_id = @id
            """);
        command.Parameters.AddWithValue("id", alertId);
        command.Parameters.AddWithValue("by", username);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }
}
