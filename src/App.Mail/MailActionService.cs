using System.Text.Json;
using App.Core.Accounts;
using App.Core.Mail;
using App.Core.Time;
using App.Data.Sqlite;

namespace App.Mail;

/// <summary>Local state and server intent commit together. Never executes a network request on the UI thread.</summary>
public sealed class MailActionService(SqliteWriteQueue writes, IActiveAccountScope active, IAppClock clock) : IMailActionService
{
    public Task ApplyAsync(IReadOnlyList<string> messageIds, MailAction action, string? destinationFolderId = null, CancellationToken token = default) => Task.Run(async () =>
    {
        var accountId = active.AccountId ?? throw new ArgumentException("ComposeAccountRequired");
        if (messageIds.Count is < 1 or > 500) throw new ArgumentException("MailChooseMessages");
        var ids = messageIds.Select(long.Parse).Distinct().ToArray();
        await writes.ExecuteAsync(async (connection, transaction, ct) =>
        {
            string? destination = null;
            if (action is MailAction.Move or MailAction.Archive or MailAction.Delete or MailAction.Junk)
            {
                await using var find = connection.CreateCommand(); find.Transaction = transaction;
                find.CommandText = action == MailAction.Move
                    ? "SELECT server_path FROM folders WHERE id=$value AND account_id=$account"
                    : "SELECT server_path FROM folders WHERE role=$value AND account_id=$account LIMIT 1";
                find.Parameters.AddWithValue("$account", accountId);
                find.Parameters.AddWithValue("$value", action == MailAction.Move ? destinationFolderId ?? "" : action == MailAction.Delete ? "trash" : action == MailAction.Junk ? "junk" : "archive");
                destination = (string?)await find.ExecuteScalarAsync(ct) ?? throw new ArgumentException("MailDestinationMissing");
            }
            foreach (var id in ids)
            {
                await using var query = connection.CreateCommand(); query.Transaction = transaction;
                query.CommandText = "SELECT m.server_id,m.flags FROM messages m JOIN folders f ON f.id=m.folder_id WHERE m.id=$id AND f.account_id=$account";
                query.Parameters.AddWithValue("$id", id); query.Parameters.AddWithValue("$account", accountId);
                string server; int flags;
                await using (var reader = await query.ExecuteReaderAsync(ct))
                {
                    if (!await reader.ReadAsync(ct) || reader.IsDBNull(0)) throw new ArgumentException("MailMessageUnavailable");
                    server = reader.GetString(0); flags = reader.GetInt32(1);
                }
                var newFlags = action switch { MailAction.MarkRead => flags | 1, MailAction.MarkUnread => flags & ~1, MailAction.Flag => flags | 2, MailAction.Unflag => flags & ~2, _ => flags };
                var names = new List<string>(); if ((newFlags & 1) != 0) names.Add("Seen"); if ((newFlags & 2) != 0) names.Add("Flagged");
                if ((newFlags & 4) != 0) names.Add("Answered"); if ((newFlags & 8) != 0) names.Add("Draft"); if ((newFlags & 16) != 0) names.Add("Deleted");
                await using var update = connection.CreateCommand(); update.Transaction = transaction;
                update.CommandText = """
                    UPDATE messages SET flags=$flags WHERE id=$id;
                    INSERT INTO pending_ops(account_id,kind,target,payload_json,created_utc,state) VALUES($account,$kind,$target,$payload,$now,'pending');
                    """;
                update.Parameters.AddWithValue("$flags", newFlags); update.Parameters.AddWithValue("$id", id); update.Parameters.AddWithValue("$account", accountId);
                update.Parameters.AddWithValue("$kind", destination is null ? "flag" : "move"); update.Parameters.AddWithValue("$target", server);
                update.Parameters.AddWithValue("$payload", destination is null ? JsonSerializer.Serialize(new { flags = names }) : JsonSerializer.Serialize(new { destination }));
                update.Parameters.AddWithValue("$now", clock.GetCurrentInstant().ToUnixTimeMilliseconds()); await update.ExecuteNonQueryAsync(ct);
            }
        }, token);
    }, token);
}
