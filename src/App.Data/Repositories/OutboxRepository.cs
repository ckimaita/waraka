using App.Data.Models;
using App.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class OutboxRepository(SqliteWriteQueue writeQueue, SqliteConnectionFactory connectionFactory)
{
    public Task<long> EnqueueAsync(
        long? accountId,
        byte[]? rawMime,
        long? sendAfterUtc,
        CancellationToken cancellationToken = default) =>
        writeQueue.ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
				INSERT INTO outbox(account_id, raw_mime, send_after_utc, state)
				VALUES ($accountId, $rawMime, $sendAfterUtc, 'pending');
				SELECT last_insert_rowid();
				""";
            command.Parameters.AddWithValue("$accountId", (object?)accountId ?? DBNull.Value);
            command.Parameters.AddWithValue("$rawMime", (object?)rawMime ?? DBNull.Value);
            command.Parameters.AddWithValue("$sendAfterUtc", (object?)sendAfterUtc ?? DBNull.Value);
            return Convert.ToInt64(await command.ExecuteScalarAsync(token));
        }, cancellationToken);

    public async Task<IReadOnlyList<OutboxRecord>> GetPendingAsync(long nowUtc, int limit = 100, CancellationToken cancellationToken = default, long? accountId = null)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
			SELECT id, account_id, raw_mime, send_after_utc, attempts, last_error, state
			FROM outbox
			WHERE state = 'pending' AND (send_after_utc IS NULL OR send_after_utc <= $nowUtc) AND ($account IS NULL OR account_id=$account)
			ORDER BY id
			LIMIT $limit;
			""";
        command.Parameters.AddWithValue("$nowUtc", nowUtc);
        command.Parameters.AddWithValue("$limit", limit);
        command.Parameters.AddWithValue("$account", (object?)accountId ?? DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var records = new List<OutboxRecord>();
        while (await reader.ReadAsync(cancellationToken))
        {
            records.Add(new OutboxRecord(
                reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetInt64(1),
                reader.IsDBNull(2) ? null : (byte[])reader[2], reader.IsDBNull(3) ? null : reader.GetInt64(3),
                reader.GetInt32(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetString(6)));
        }

        return records;
    }
    public Task<bool> ClaimAsync(long id, long nowUtc, CancellationToken token = default) => writeQueue.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE outbox SET state='sending',attempts=attempts+1 WHERE id=$id AND state='pending' AND (send_after_utc IS NULL OR send_after_utc<=$now)";
        command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$now", nowUtc); return await command.ExecuteNonQueryAsync(ct) == 1;
    }, token);
    public Task SetStateAsync(long id, string state, string? errorCode, CancellationToken token = default, long? submittedUtc = null) => writeQueue.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE outbox SET state=$state,last_error=$code,submitted_utc=CASE WHEN $state='sent' THEN $submitted ELSE submitted_utc END WHERE id=$id";
        command.Parameters.AddWithValue("$submitted", (object?)submittedUtc ?? DBNull.Value); command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$state", state); command.Parameters.AddWithValue("$code", (object?)errorCode ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(ct);
    }, token);
    public Task<bool> UndoAsync(long id, CancellationToken token = default) => writeQueue.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE outbox SET state='cancelled' WHERE id=$id AND state='pending'";
        command.Parameters.AddWithValue("$id", id); return await command.ExecuteNonQueryAsync(ct) == 1;
    }, token);

    public Task RecoverInterruptedAsync(CancellationToken token = default) => writeQueue.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE outbox SET state='needs_review',last_error='SendOutcomeUnknown' WHERE state IN ('sending','recovering')";
        await command.ExecuteNonQueryAsync(ct);
    }, token);
    public Task<IReadOnlyList<App.Core.Mail.OutboxReviewItem>> GetReviewAsync(CancellationToken token = default) => Task.Run<IReadOnlyList<App.Core.Mail.OutboxReviewItem>>(async () =>
    {
        await using var connection = await connectionFactory.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT o.id,a.display_name FROM outbox o JOIN accounts a ON a.id=o.account_id WHERE o.state='needs_review' OR (o.state='pending' AND o.last_error IS NOT NULL) ORDER BY o.id";
        await using var reader = await command.ExecuteReaderAsync(token); var result = new List<App.Core.Mail.OutboxReviewItem>();
        while (await reader.ReadAsync(token)) result.Add(new(reader.GetInt64(0), reader.GetString(1))); return result;
    }, token);
    public Task ReleaseRecoveryAsync(long id, CancellationToken token = default) => writeQueue.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE outbox SET state='needs_review',last_error='SendOutcomeUnknown' WHERE id=$id AND state='recovering'";
        command.Parameters.AddWithValue("$id", id); await command.ExecuteNonQueryAsync(ct);
    }, token);
    public Task<OutboxRecord?> ReserveRecoveryAsync(long id, CancellationToken token = default) => writeQueue.ExecuteAsync<OutboxRecord?>(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE outbox SET state='recovering' WHERE id=$id AND (state='needs_review' OR (state='pending' AND last_error IS NOT NULL))";
        command.Parameters.AddWithValue("$id", id); if (await command.ExecuteNonQueryAsync(ct) != 1) return null;
        command.CommandText = "SELECT account_id,raw_mime FROM outbox WHERE id=$id";
        await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) return null;
        return new(id, reader.IsDBNull(0) ? null : reader.GetInt64(0), reader.IsDBNull(1) ? null : (byte[])reader[1], null, 0, null, "recovering");
    }, token);

}
