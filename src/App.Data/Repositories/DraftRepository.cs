using App.Core.Mail;
using App.Data.Sqlite;
using System.Text.Json;

namespace App.Data.Repositories;

public sealed record DraftSyncRecord(string Id, long AccountId, byte[] RawMime, string? ServerId, long Revision, string State);
public sealed record ProtectedDraftStage(long Revision, bool NeedsProtection);
public sealed class DraftRepository(SqliteWriteQueue writes, SqliteConnectionFactory connections)
{
    public Task<ProtectedDraftStage> StageProtectedAsync(string id, ComposeDraft draft, byte[] mime, CancellationToken token = default) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO drafts(id,account_id,raw_mime,compose_json,revision,state) VALUES($id,$account,$mime,$json,1,'local_only')
            ON CONFLICT(id) DO UPDATE SET raw_mime=$mime,compose_json=$json,revision=revision+1,state='local_only'
              WHERE drafts.account_id=$account AND drafts.state<>'deleting' AND (drafts.compose_json<>$json OR drafts.state IN ('dirty','clean'));
            """;
        command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$account", draft.AccountId);
        command.Parameters.AddWithValue("$mime", mime); command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(draft)); await command.ExecuteNonQueryAsync(ct);
        command.CommandText = "SELECT revision,state FROM drafts WHERE id=$id AND account_id=$account";
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct) || reader.GetString(1) == "deleting") throw new InvalidOperationException("Draft is unavailable.");
        return new ProtectedDraftStage(reader.GetInt64(0), reader.GetString(1) == "local_only");
    }, token);
    public Task CompleteProtectionAsync(string id, long accountId, long revision, byte[] mime, CancellationToken token = default) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE drafts SET raw_mime=$mime,state='protected_dirty' WHERE id=$id AND account_id=$account AND revision=$revision AND state='local_only'";
        command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$account", accountId); command.Parameters.AddWithValue("$revision", revision); command.Parameters.AddWithValue("$mime", mime); await command.ExecuteNonQueryAsync(ct);
    }, token);
    public async Task<bool> IsLocalOnlyAsync(string id, CancellationToken token = default)
    {
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT state='local_only' FROM drafts WHERE id=$id"; command.Parameters.AddWithValue("$id", id);
        return await command.ExecuteScalarAsync(token) is long value && value != 0;
    }
    public Task RecoverOutgoingAsync(long outboxId, ComposeDraft draft, byte[] mime, CancellationToken token = default) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        var id = $"outbox-{outboxId}";
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.Parameters.AddWithValue("$outbox", outboxId); command.Parameters.AddWithValue("$account", draft.AccountId);
        command.CommandText = "SELECT account_id FROM outbox WHERE id=$outbox AND state='recovering'";
        if (await command.ExecuteScalarAsync(ct) is not long account || account != draft.AccountId) throw new InvalidOperationException("Recovery reservation is unavailable.");
        command.CommandText = "INSERT INTO drafts(id,account_id,raw_mime,compose_json,revision,state) VALUES($id,$account,$mime,$json,1,$state) ON CONFLICT(id) DO NOTHING";
        command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$mime", mime); command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(draft));
        command.Parameters.AddWithValue("$state", draft.Smime?.Encrypt == true ? "local_only" : "dirty"); await command.ExecuteNonQueryAsync(ct);
        command.CommandText = "SELECT count(*) FROM drafts WHERE id=$id AND account_id=$account AND state<>'deleting'";
        if (Convert.ToInt64(await command.ExecuteScalarAsync(ct)) != 1) throw new InvalidOperationException("Existing recovery draft requires review.");
        command.CommandText = "UPDATE outbox SET state='cancelled',last_error=NULL WHERE id=$outbox AND state='recovering'";
        if (await command.ExecuteNonQueryAsync(ct) != 1) throw new InvalidOperationException("Recovery reservation changed.");
    }, token);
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
        command.CommandText = "SELECT id,account_id,raw_mime,server_id,revision,state FROM drafts WHERE account_id=$account AND state IN ('dirty','protected_dirty','deleting')"; command.Parameters.AddWithValue("$account", accountId);
        await using var reader = await command.ExecuteReaderAsync(token); var result = new List<DraftSyncRecord>();
        while (await reader.ReadAsync(token)) result.Add(new(reader.GetString(0), reader.GetInt64(1), (byte[])reader[2], reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetInt64(4), reader.GetString(5))); return result;
    }
    public Task MarkSyncedAsync(DraftSyncRecord draft, string serverId, CancellationToken token) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE drafts SET server_id=$server,state=CASE WHEN revision=$revision AND state='dirty' THEN 'clean' WHEN revision=$revision AND state='protected_dirty' THEN 'protected_clean' ELSE state END WHERE id=$id";
        command.Parameters.AddWithValue("$server", serverId); command.Parameters.AddWithValue("$revision", draft.Revision); command.Parameters.AddWithValue("$id", draft.Id); await command.ExecuteNonQueryAsync(ct);
    }, token);
    public Task DiscardAsync(string id, CancellationToken token = default) => UpdateAsync(id, "UPDATE drafts SET state='deleting' WHERE id=$id", token);
    public Task DeleteAsync(string id, CancellationToken token = default) => UpdateAsync(id, "DELETE FROM drafts WHERE id=$id AND state='deleting'", token);
    private Task UpdateAsync(string id, string sql, CancellationToken token) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandText = sql; command.Parameters.AddWithValue("$id", id); await command.ExecuteNonQueryAsync(ct);
    }, token);
}
