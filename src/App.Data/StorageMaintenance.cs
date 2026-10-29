using App.Core.Storage;
using App.Data.Sqlite;

namespace App.Data;

public sealed class StorageMaintenance(SqliteWriteQueue writes, SqliteConnectionFactory connections) : IStorageMaintenance
{
    public Task<IReadOnlyList<AccountStorageUsage>> GetUsageAsync(CancellationToken cancellationToken = default) => Task.Run<IReadOnlyList<AccountStorageUsage>>(async () =>
    {
        await using var connection = await connections.OpenAsync(cancellationToken); await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT a.id,a.display_name,
              (SELECT count(*) FROM messages m JOIN folders f ON f.id=m.folder_id WHERE f.account_id=a.id),
              COALESCE((SELECT sum(length(b.data)) FROM attachment_blobs b WHERE EXISTS
                (SELECT 1 FROM attachments att JOIN messages m ON m.id=att.message_id JOIN folders f ON f.id=m.folder_id
                 WHERE att.content_hash=b.content_hash AND f.account_id=a.id)),0)
            FROM accounts a ORDER BY a.display_name
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken); var result = new List<AccountStorageUsage>();
        while (await reader.ReadAsync(cancellationToken)) result.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2), reader.GetInt64(3)));
        return result;
    }, cancellationToken);

    public Task<bool> CheckIntegrityAsync(CancellationToken cancellationToken = default) => writes.ExecuteExclusiveAsync(async (connection, token) =>
    {
        await using var command = connection.CreateCommand(); command.CommandText = "PRAGMA integrity_check";
        return Equals(await command.ExecuteScalarAsync(token), "ok");
    }, cancellationToken);
    public async Task VacuumAsync(CancellationToken cancellationToken = default) => await writes.ExecuteExclusiveAsync(async (connection, token) =>
    {
        await using var command = connection.CreateCommand(); command.CommandText = "VACUUM"; await command.ExecuteNonQueryAsync(token); return true;
    }, cancellationToken);
}
