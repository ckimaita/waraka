using App.Core.Storage;
using App.Data.Sqlite;

namespace App.Data;

public sealed class AppPreferences(SqliteConnectionFactory connections, SqliteWriteQueue writes) : IAppPreferences
{
    public Task<string?> GetThemeAsync(CancellationToken token = default) => Task.Run(async () =>
    {
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM settings WHERE key='ui.theme'"; return await command.ExecuteScalarAsync(token) as string;
    }, token);
    public Task SetThemeAsync(string theme, CancellationToken token = default)
    {
        if (theme is not ("system" or "light" or "dark")) throw new ArgumentOutOfRangeException(nameof(theme));
        return writes.ExecuteAsync(async (connection, transaction, ct) =>
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = "INSERT INTO settings(key,value) VALUES('ui.theme',$theme) ON CONFLICT(key) DO UPDATE SET value=$theme";
            command.Parameters.AddWithValue("$theme", theme); await command.ExecuteNonQueryAsync(ct);
        }, token);
    }
    public Task<string?> GetSignatureAsync(long accountId, CancellationToken token = default) => Task.Run(async () =>
    {
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM settings WHERE key=$key";
        command.Parameters.AddWithValue("$key", "compose.signature." + accountId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return await command.ExecuteScalarAsync(token) as string;
    }, token);
    public Task SetSignatureAsync(long accountId, string signature, CancellationToken token = default)
    {
        if (signature.Length > 16384) throw new ArgumentOutOfRangeException(nameof(signature));
        return writes.ExecuteAsync(async (connection, transaction, ct) =>
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = "INSERT INTO settings(key,value) SELECT $key,$value WHERE EXISTS(SELECT 1 FROM accounts WHERE id=$account) ON CONFLICT(key) DO UPDATE SET value=$value";
            command.Parameters.AddWithValue("$key", "compose.signature." + accountId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$value", signature); command.Parameters.AddWithValue("$account", accountId);
            await command.ExecuteNonQueryAsync(ct);
        }, token);
    }
    public Task<long?> GetActiveAccountAsync(CancellationToken token = default) => Task.Run<long?>(async () =>
    {
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand(); command.CommandText = "SELECT value FROM settings WHERE key='account.active'";
        return long.TryParse(await command.ExecuteScalarAsync(token) as string, out var id) ? id : null;
    }, token);
    public Task SetActiveAccountAsync(long? id, CancellationToken token = default) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "INSERT INTO settings(key,value) VALUES('account.active',$id) ON CONFLICT(key) DO UPDATE SET value=$id";
        command.Parameters.AddWithValue("$id", id?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""); await command.ExecuteNonQueryAsync(ct);
    }, token);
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
