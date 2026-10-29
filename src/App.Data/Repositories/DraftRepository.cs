using App.Core.Mail;
using App.Data.Sqlite;
using System.Text.Json;

namespace App.Data.Repositories;

public sealed record DraftSyncRecord(string Id, long AccountId, byte[] RawMime, string? ServerId, long Revision, string State);
public sealed class DraftRepository(SqliteWriteQueue writes, SqliteConnectionFactory connections)
{
    public Task SaveAsync(string id, ComposeDraft draft, byte[] mime, CancellationToken token = default) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO drafts(id,account_id,raw_mime,compose_json,revision,state) VALUES($id,$account,$mime,$json,1,'dirty')
            ON CONFLICT(id) DO UPDATE SET raw_mime=$mime,compose_json=$json,revision=revision+1,state='dirty'
              WHERE drafts.compose_json<>$json AND drafts.account_id=$account;
            """;
        command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$account", draft.AccountId);
        command.Parameters.AddWithValue("$mime", mime); command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(draft)); await command.ExecuteNonQueryAsync(ct);
    }, token);
    public Task<IReadOnlyList<LocalComposeDraft>> ListAsync(long accountId, CancellationToken token = default) => Task.Run<IReadOnlyList<LocalComposeDraft>>(async () =>
    {
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id,compose_json FROM drafts WHERE account_id=$account AND state<>'deleting' ORDER BY id"; command.Parameters.AddWithValue("$account", accountId);
        await using var reader = await command.ExecuteReaderAsync(token); var result = new List<LocalComposeDraft>();
        while (await reader.ReadAsync(token)) result.Add(new(reader.GetString(0), JsonSerializer.Deserialize<ComposeDraft>(reader.GetString(1))!)); return result;
    }, token);
    public async Task<IReadOnlyList<DraftSyncRecord>> PendingAsync(long accountId, CancellationToken token)
    {
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id,account_id,raw_mime,server_id,revision,state FROM drafts WHERE account_id=$account AND state<>'clean'"; command.Parameters.AddWithValue("$account", accountId);
        await using var reader = await command.ExecuteReaderAsync(token); var result = new List<DraftSyncRecord>();
        while (await reader.ReadAsync(token)) result.Add(new(reader.GetString(0), reader.GetInt64(1), (byte[])reader[2], reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetInt64(4), reader.GetString(5))); return result;
    }
    public Task MarkSyncedAsync(DraftSyncRecord draft, string serverId, CancellationToken token) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE drafts SET server_id=$server,state=CASE WHEN revision=$revision AND state='dirty' THEN 'clean' ELSE state END WHERE id=$id";
        command.Parameters.AddWithValue("$server", serverId); command.Parameters.AddWithValue("$revision", draft.Revision); command.Parameters.AddWithValue("$id", draft.Id); await command.ExecuteNonQueryAsync(ct);
    }, token);
    public Task DiscardAsync(string id, CancellationToken token = default) => UpdateAsync(id, "UPDATE drafts SET state='deleting' WHERE id=$id", token);
    public Task DeleteAsync(string id, CancellationToken token = default) => UpdateAsync(id, "DELETE FROM drafts WHERE id=$id AND state='deleting'", token);
    private Task UpdateAsync(string id, string sql, CancellationToken token) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandText = sql; command.Parameters.AddWithValue("$id", id); await command.ExecuteNonQueryAsync(ct);
    }, token);
}
