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

	public async Task<IReadOnlyList<OutboxRecord>> GetPendingAsync(long nowUtc, int limit = 100, CancellationToken cancellationToken = default)
	{
		await using var connection = await connectionFactory.OpenAsync(cancellationToken);
		await using var command = connection.CreateCommand();
		command.CommandText = """
			SELECT id, account_id, raw_mime, send_after_utc, attempts, last_error, state
			FROM outbox
			WHERE state = 'pending' AND (send_after_utc IS NULL OR send_after_utc <= $nowUtc)
			ORDER BY id
			LIMIT $limit;
			""";
		command.Parameters.AddWithValue("$nowUtc", nowUtc);
		command.Parameters.AddWithValue("$limit", limit);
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
}
