using App.Core.Time;
using App.Data.Models;
using App.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class PendingOperationRepository(SqliteWriteQueue writeQueue, SqliteConnectionFactory connectionFactory, IAppClock clock)
{
    public Task<long> EnqueueAsync(
        long? accountId,
        string kind,
        string target,
        string payloadJson,
        CancellationToken cancellationToken = default) =>
        writeQueue.ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
				INSERT INTO pending_ops(account_id, kind, target, payload_json, created_utc, state)
				VALUES ($accountId, $kind, $target, $payloadJson, $createdUtc, 'pending');
				SELECT last_insert_rowid();
				""";
            command.Parameters.AddWithValue("$accountId", (object?)accountId ?? DBNull.Value);
            command.Parameters.AddWithValue("$kind", kind);
            command.Parameters.AddWithValue("$target", target);
            command.Parameters.AddWithValue("$payloadJson", payloadJson);
            command.Parameters.AddWithValue("$createdUtc", clock.GetCurrentInstant().ToUnixTimeMilliseconds());
            return Convert.ToInt64(await command.ExecuteScalarAsync(token));
        }, cancellationToken);

    public async Task<IReadOnlyList<PendingOperationRecord>> GetPendingAsync(int limit = 100, CancellationToken cancellationToken = default, long? accountId = null)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
			SELECT id, account_id, kind, target, payload_json, created_utc, attempts, state
			FROM pending_ops
			WHERE state = 'pending' AND ($account IS NULL OR account_id=$account)
			ORDER BY id
			LIMIT $limit;
			""";
        command.Parameters.AddWithValue("$limit", limit);
        command.Parameters.AddWithValue("$account", (object?)accountId ?? DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var operations = new List<PendingOperationRecord>();
        while (await reader.ReadAsync(cancellationToken))
        {
            operations.Add(new PendingOperationRecord(
                reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetInt64(1), reader.GetString(2),
                reader.GetString(3), reader.GetString(4), reader.GetInt64(5), reader.GetInt32(6), reader.GetString(7)));
        }

        return operations;
    }

    public Task MarkCompletedAsync(long id, CancellationToken cancellationToken = default) => UpdateStateAsync(id, "completed", cancellationToken);

    public Task MarkFailedAsync(long id, CancellationToken cancellationToken = default) => UpdateStateAsync(id, "failed", cancellationToken);

    private Task UpdateStateAsync(long id, string state, CancellationToken cancellationToken) =>
        writeQueue.ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "UPDATE pending_ops SET state = $state, attempts = attempts + 1 WHERE id = $id;";
            command.Parameters.AddWithValue("$state", state);
            command.Parameters.AddWithValue("$id", id);
            await command.ExecuteNonQueryAsync(token);
        }, cancellationToken);
}
