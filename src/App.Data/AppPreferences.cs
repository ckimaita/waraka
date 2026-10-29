using App.Core.Storage;
using App.Data.Sqlite;

namespace App.Data;

public sealed class AppPreferences(SqliteConnectionFactory connections, SqliteWriteQueue writes) : IAppPreferences
{
    public Task<string?> GetCultureAsync(CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        await using var connection = await connections.OpenAsync(cancellationToken); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM settings WHERE key='ui.culture'"; return await command.ExecuteScalarAsync(cancellationToken) as string;
    }, cancellationToken);
    public Task SetCultureAsync(string culture, CancellationToken cancellationToken = default) => writes.ExecuteAsync(async (connection, transaction, token) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "INSERT INTO settings(key,value) VALUES('ui.culture',$culture) ON CONFLICT(key) DO UPDATE SET value=$culture";
        command.Parameters.AddWithValue("$culture", culture); await command.ExecuteNonQueryAsync(token);
    }, cancellationToken);
}
