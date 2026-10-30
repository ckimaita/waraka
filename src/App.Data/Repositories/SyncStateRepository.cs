using App.Core.Time;
using App.Data.Models;
using App.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class SyncStateRepository(SqliteWriteQueue writeQueue, SqliteConnectionFactory connectionFactory, IAppClock clock)
{
    public async Task<SyncStateRecord?> GetAsync(long accountId, string collectionKey, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, account_id, collection_key, cursor, uidvalidity, uidnext, highestmodseq, etag, updated_utc FROM sync_state WHERE account_id = $accountId AND collection_key = $collectionKey";
        command.Parameters.AddWithValue("$accountId", accountId);
        command.Parameters.AddWithValue("$collectionKey", collectionKey);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        return Read(reader);
    }

    public Task UpsertAsync(long accountId, string collectionKey, string? cursor = null, long? uidValidity = null, long? uidNext = null, long? highestModSequence = null, string? etag = null, CancellationToken cancellationToken = default) =>
        writeQueue.ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
				INSERT INTO sync_state(account_id, collection_key, cursor, uidvalidity, uidnext, highestmodseq, etag, updated_utc)
				VALUES ($accountId, $collectionKey, $cursor, $uidValidity, $uidNext, $highestModSequence, $etag, $updatedUtc)
				ON CONFLICT(account_id, collection_key) DO UPDATE SET cursor = excluded.cursor, uidvalidity = excluded.uidvalidity, uidnext = excluded.uidnext, highestmodseq = excluded.highestmodseq, etag = excluded.etag, updated_utc = excluded.updated_utc;
				""";
            command.Parameters.AddWithValue("$accountId", accountId);
            command.Parameters.AddWithValue("$collectionKey", collectionKey);
            command.Parameters.AddWithValue("$cursor", (object?)cursor ?? DBNull.Value);
            command.Parameters.AddWithValue("$uidValidity", (object?)uidValidity ?? DBNull.Value);
            command.Parameters.AddWithValue("$uidNext", (object?)uidNext ?? DBNull.Value);
            command.Parameters.AddWithValue("$highestModSequence", (object?)highestModSequence ?? DBNull.Value);
            command.Parameters.AddWithValue("$etag", (object?)etag ?? DBNull.Value);
            command.Parameters.AddWithValue("$updatedUtc", clock.GetCurrentInstant().ToUnixTimeMilliseconds());
            await command.ExecuteNonQueryAsync(token);
        }, cancellationToken);

    private static SyncStateRecord Read(Microsoft.Data.Sqlite.SqliteDataReader reader) => new(
        reader.GetInt64(0), reader.GetInt64(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3),
        reader.IsDBNull(4) ? null : reader.GetInt64(4), reader.IsDBNull(5) ? null : reader.GetInt64(5),
        reader.IsDBNull(6) ? null : reader.GetInt64(6), reader.IsDBNull(7) ? null : reader.GetString(7), reader.GetInt64(8));
}
