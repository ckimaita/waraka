using App.Data.Sqlite;

namespace App.Data.Repositories;

public sealed record StoredMessageIdentity(long AccountId, long FolderId, string FolderPath, string? ServerId);

public sealed class MessageIdentityRepository(SqliteConnectionFactory connections)
{
    public async Task<StoredMessageIdentity?> FindAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT f.account_id,f.id,f.server_path,m.server_id FROM messages m JOIN folders f ON f.id=m.folder_id WHERE m.id=$id";
        command.Parameters.AddWithValue("$id", id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new(reader.GetInt64(0), reader.GetInt64(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3)) : null;
    }
}
