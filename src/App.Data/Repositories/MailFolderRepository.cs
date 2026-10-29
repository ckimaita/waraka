using App.Data.Models;
using App.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class MailFolderRepository(SqliteWriteQueue writeQueue, SqliteConnectionFactory connectionFactory)
{
    public Task<long> UpsertAsync(long accountId, string serverPath, string? role, long? uidValidity, long? uidNext, long? highestModSequence, string? deltaToken, CancellationToken cancellationToken = default) =>
        writeQueue.ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
				INSERT INTO folders(account_id, server_path, role, uidvalidity, uidnext, highestmodseq, delta_token)
				VALUES ($accountId, $serverPath, $role, $uidValidity, $uidNext, $highestModSequence, $deltaToken)
				ON CONFLICT(account_id, server_path) DO UPDATE SET role = excluded.role, uidvalidity = excluded.uidvalidity, uidnext = excluded.uidnext, highestmodseq = excluded.highestmodseq, delta_token = excluded.delta_token;
				SELECT id FROM folders WHERE account_id = $accountId AND server_path = $serverPath;
				""";
            command.Parameters.AddWithValue("$accountId", accountId);
            command.Parameters.AddWithValue("$serverPath", serverPath);
            command.Parameters.AddWithValue("$role", (object?)role ?? DBNull.Value);
            command.Parameters.AddWithValue("$uidValidity", (object?)uidValidity ?? DBNull.Value);
            command.Parameters.AddWithValue("$uidNext", (object?)uidNext ?? DBNull.Value);
            command.Parameters.AddWithValue("$highestModSequence", (object?)highestModSequence ?? DBNull.Value);
            command.Parameters.AddWithValue("$deltaToken", (object?)deltaToken ?? DBNull.Value);
            return Convert.ToInt64(await command.ExecuteScalarAsync(token));
        }, cancellationToken);

    public async Task<IReadOnlyList<MailFolderRecord>> GetForAccountAsync(long accountId, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, account_id, server_path, role, uidvalidity, uidnext, highestmodseq, delta_token, (SELECT count(*) FROM messages m WHERE m.folder_id=folders.id AND (m.flags & 1)=0) FROM folders WHERE account_id = $accountId ORDER BY server_path;";
        command.Parameters.AddWithValue("$accountId", accountId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var folders = new List<MailFolderRecord>();
        while (await reader.ReadAsync(cancellationToken)) folders.Add(new(reader.GetInt64(0), reader.GetInt64(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetInt64(4), reader.IsDBNull(5) ? null : reader.GetInt64(5), reader.IsDBNull(6) ? null : reader.GetInt64(6), reader.IsDBNull(7) ? null : reader.GetString(7), reader.GetInt32(8)));
        return folders;
    }
}
