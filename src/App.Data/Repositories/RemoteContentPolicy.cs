using App.Core.Mail;
using App.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class RemoteContentPolicy(SqliteConnectionFactory connections, SqliteWriteQueue writes) : IRemoteContentPolicy
{
    public Task<bool> IsAllowedAsync(string sender, CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        await using var connection = await connections.OpenAsync(cancellationToken); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM sender_content_permissions WHERE sender=$sender";
        command.Parameters.AddWithValue("$sender", sender); return (long)(await command.ExecuteScalarAsync(cancellationToken))! > 0;
    }, cancellationToken);
    public Task AllowAsync(string sender, CancellationToken cancellationToken = default) => writes.ExecuteAsync(async (connection, transaction, token) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "INSERT OR IGNORE INTO sender_content_permissions(sender) VALUES($sender)";
        command.Parameters.AddWithValue("$sender", sender); await command.ExecuteNonQueryAsync(token);
    }, cancellationToken);
}
