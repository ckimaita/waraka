using App.Core.Time;
using App.Data.Models;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class AccountRepository(SqliteWriteQueue writeQueue, SqliteConnectionFactory connectionFactory, IAppClock clock)
{
    public Task<long> AddAsync(
        string displayName,
        string kind,
        string email,
        string configJson,
        string secretReference,
        string syncPolicyJson,
        CancellationToken cancellationToken = default) =>
        writeQueue.ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
				INSERT INTO accounts(display_name, kind, email, config_json, secret_ref, sync_policy_json, created_utc)
				VALUES ($displayName, $kind, $email, $configJson, $secretRef, $syncPolicyJson, $createdUtc);
				SELECT last_insert_rowid();
				""";
            command.Parameters.AddWithValue("$displayName", displayName);
            command.Parameters.AddWithValue("$kind", kind);
            command.Parameters.AddWithValue("$email", email);
            command.Parameters.AddWithValue("$configJson", configJson);
            command.Parameters.AddWithValue("$secretRef", secretReference);
            command.Parameters.AddWithValue("$syncPolicyJson", syncPolicyJson);
            command.Parameters.AddWithValue("$createdUtc", clock.GetCurrentInstant().ToUnixTimeMilliseconds());
            return Convert.ToInt64(await command.ExecuteScalarAsync(token));
        }, cancellationToken);

    public async Task<AccountRecord?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, display_name, kind, email, config_json, secret_ref, sync_policy_json, created_utc FROM accounts WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new AccountRecord(
                reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetInt64(7))
            : null;
    }

    public async Task<IReadOnlyList<AccountRecord>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, display_name, kind, email, config_json, secret_ref, sync_policy_json, created_utc FROM accounts ORDER BY display_name;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var accounts = new List<AccountRecord>();
        while (await reader.ReadAsync(cancellationToken))
        {
            accounts.Add(new AccountRecord(
                reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetInt64(7)));
        }

        return accounts;
    }

    public Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default) =>
        writeQueue.ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            await using var signature = connection.CreateCommand(); signature.Transaction = transaction;
            signature.CommandText = "DELETE FROM settings WHERE key=$key";
            signature.Parameters.AddWithValue("$key", "compose.signature." + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await signature.ExecuteNonQueryAsync(token);
            command.CommandText = "DELETE FROM accounts WHERE id = $id;";
            command.Parameters.AddWithValue("$id", id);
            var affected = await command.ExecuteNonQueryAsync(token);
            return affected > 0;
        }, cancellationToken);
    public Task SavePolicyAsync(long id, App.Core.Accounts.AccountSyncPolicy policy, CancellationToken token = default) => writeQueue.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE accounts SET sync_policy_json=$json WHERE id=$id";
        command.Parameters.AddWithValue("$json", App.Core.Accounts.AccountConfigSerializer.SerializeSyncPolicy(policy)); command.Parameters.AddWithValue("$id", id);
        if (await command.ExecuteNonQueryAsync(ct) != 1) throw new ArgumentException();
        command.Parameters.Clear(); command.CommandText = "UPDATE sync_state SET cursor=NULL,updated_utc=0 WHERE account_id=$account";
        command.Parameters.AddWithValue("$account", id); await command.ExecuteNonQueryAsync(ct);
    }, token);
}
