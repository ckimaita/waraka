using App.Core.Mail;
using App.Core.Providers;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;
using NodaTime;

namespace App.Data.Repositories;

public sealed record StoredAttachment(long AccountId, string? ServerId, string PartId, string? Hash, string? MimeType, long? Size);
public sealed class AttachmentRepository(SqliteWriteQueue writes, SqliteConnectionFactory connections)
{
    public Task IndexAsync(long messageId, IReadOnlyList<AttachmentInfo> parts, CancellationToken token = default) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        foreach (var part in parts.Take(500))
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO attachments(message_id,part_id,filename,mime_type,type_group,size,direction,sender_addr,received_utc)
                SELECT m.id,$part,$name,$mime,$type,$size,CASE WHEN f.role='sent' THEN 'sent' ELSE 'received' END,m.from_addr,COALESCE(m.date_utc,0)
                FROM messages m JOIN folders f ON f.id=m.folder_id WHERE m.id=$message
                  AND NOT EXISTS(SELECT 1 FROM attachments WHERE message_id=m.id AND part_id=$part);
                """;
            var name = string.IsNullOrWhiteSpace(part.FileName) ? "attachment" : part.FileName;
            command.Parameters.AddWithValue("$message", messageId); command.Parameters.AddWithValue("$part", part.Id); command.Parameters.AddWithValue("$name", name);
            command.Parameters.AddWithValue("$mime", (object?)part.ContentType ?? DBNull.Value); command.Parameters.AddWithValue("$type", AttachmentNames.TypeGroup(part.ContentType, name));
            command.Parameters.AddWithValue("$size", (object?)part.Size ?? DBNull.Value); await command.ExecuteNonQueryAsync(ct);
        }
        await using var marker = connection.CreateCommand(); marker.Transaction = transaction;
        marker.CommandText = "UPDATE messages SET has_attachments=1 WHERE id=$id AND EXISTS(SELECT 1 FROM attachments WHERE message_id=$id AND is_inline=0)";
        marker.Parameters.AddWithValue("$id", messageId); await marker.ExecuteNonQueryAsync(ct);
    }, token);

    public async Task<IReadOnlyList<AttachmentInfo>> GetForMessageAsync(long account, long messageId, CancellationToken token = default)
    {
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT a.part_id,a.filename,a.mime_type,a.size FROM attachments a JOIN messages m ON m.id=a.message_id JOIN folders f ON f.id=m.folder_id WHERE m.id=$message AND f.account_id=$account AND a.is_inline=0 ORDER BY a.id LIMIT 500";
        command.Parameters.AddWithValue("$message", messageId); command.Parameters.AddWithValue("$account", account);
        await using var reader = await command.ExecuteReaderAsync(token); var result = new List<AttachmentInfo>();
        while (await reader.ReadAsync(token)) result.Add(new(reader.GetString(0), String(reader, 1), String(reader, 2), reader.IsDBNull(3) ? null : reader.GetInt64(3)));
        return result;
    }
    public async Task<AttachmentPage> QueryAsync(long account, AttachmentQuery query, CancellationToken token = default)
    {
        if (query.Offset < 0 || query.Limit is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(query));
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        var where = "f.account_id=$account AND a.is_inline=0 AND instr(lower(a.filename),lower($search))>0";
        // Global browsing excludes special folders; explicit source-message access remains available.
        if (query.MessageId is null) where += " AND COALESCE(lower(f.role),'') NOT IN ('sent','drafts','junk','trash')";
        command.Parameters.AddWithValue("$account", account); command.Parameters.AddWithValue("$search", query.Search);
        void Filter(string sql, string key, object? value) { if (value is null) return; where += " AND " + sql; command.Parameters.AddWithValue(key, value); }
        Filter("m.id=$message", "$message", query.MessageId);
        Filter(ContactActivitySql.Match, "$contact", query.ContactId);
        Filter("a.direction=$direction", "$direction", query.Direction); Filter("a.sender_addr=$sender COLLATE NOCASE", "$sender", query.Sender);
        Filter("a.received_utc >= $since", "$since", query.Since?.ToUnixTimeMilliseconds()); Filter("a.received_utc < $before", "$before", query.Before?.ToUnixTimeMilliseconds());
        Filter("a.size >= $min", "$min", query.MinimumBytes); Filter("a.size <= $max", "$max", query.MaximumBytes);
        if (query.Types is { Count: > 0 })
        {
            var names = query.Types.Take(6).Select((type, i) => { var key = "$type" + i; command.Parameters.AddWithValue(key, type); return key; }).ToArray();
            where += " AND a.type_group IN (" + string.Join(',', names) + ")";
        }
        var from = " FROM attachments a JOIN messages m ON m.id=a.message_id JOIN folders f ON f.id=m.folder_id WHERE " + where;
        command.CommandText = "SELECT count(*)" + from; var total = Convert.ToInt64(await command.ExecuteScalarAsync(token));
        var order = query.Sort switch { "name" => "a.filename COLLATE NOCASE", "size" => "a.size DESC", "type" => "a.type_group,a.filename COLLATE NOCASE", _ => "a.received_utc DESC" };
        if (query.BySender) order = "a.sender_addr COLLATE NOCASE," + order;
        var senderCounts = query.BySender ? ",count(*) OVER (PARTITION BY COALESCE(lower(a.sender_addr),'')),COALESCE(lower(a.sender_addr),'')" : ",NULL,NULL";
        command.CommandText = "SELECT a.id,m.id,f.id,a.filename,a.mime_type,a.type_group,a.size,a.direction,a.sender_addr,m.subject,a.received_utc,a.content_hash IS NOT NULL" + senderCounts + ",m.from_name" + from + " ORDER BY " + order + ",a.id LIMIT $limit OFFSET $offset";
        command.Parameters.AddWithValue("$limit", query.Limit); command.Parameters.AddWithValue("$offset", query.Offset);
        await using var reader = await command.ExecuteReaderAsync(token); var items = new List<AttachmentOccurrence>();
        while (await reader.ReadAsync(token))
            items.Add(new AttachmentOccurrence(
                Id: reader.GetInt64(0),
                MessageId: reader.GetInt64(1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                FolderId: reader.GetInt64(2).ToString(System.Globalization.CultureInfo.InvariantCulture),
                FileName: reader.GetString(3),
                MimeType: String(reader, 4),
                TypeGroup: reader.GetString(5),
                Size: reader.IsDBNull(6) ? null : reader.GetInt64(6),
                Direction: reader.GetString(7),
                Sender: String(reader, 8),
                Subject: String(reader, 9),
                Received: Instant.FromUnixTimeMilliseconds(reader.GetInt64(10)),
                IsCached: reader.GetBoolean(11),
                SenderMatchCount: reader.IsDBNull(12) ? null : reader.GetInt64(12),
                SenderGroupKey: String(reader, 13),
                SenderDisplayName: String(reader, 14)));
        return new(items, total);
    }
    private static string? String(SqliteDataReader r, int index) => r.IsDBNull(index) ? null : r.GetString(index);
    public async Task<StoredAttachment?> FindAsync(long account, long id, CancellationToken token)
    {
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT f.account_id,m.server_id,a.part_id,a.content_hash,a.mime_type,a.size FROM attachments a JOIN messages m ON m.id=a.message_id JOIN folders f ON f.id=m.folder_id WHERE a.id=$id AND f.account_id=$account";
        command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$account", account); await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? new(reader.GetInt64(0), String(reader, 1), reader.GetString(2), String(reader, 3), String(reader, 4), reader.IsDBNull(5) ? null : reader.GetInt64(5)) : null;
    }
    public async Task<byte[]?> GetThumbnailAsync(string hash, CancellationToken token)
    {
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT data FROM attachment_thumbs WHERE content_hash=$hash"; command.Parameters.AddWithValue("$hash", hash);
        return await command.ExecuteScalarAsync(token) as byte[];
    }
    public Task CacheThumbnailAsync(string hash, byte[] png, CancellationToken token) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "INSERT INTO attachment_thumbs(content_hash,mime,data) SELECT $hash,'image/png',$data WHERE EXISTS(SELECT 1 FROM attachment_blobs WHERE content_hash=$hash) ON CONFLICT(content_hash) DO NOTHING";
        command.Parameters.AddWithValue("$hash", hash); command.Parameters.AddWithValue("$data", png); await command.ExecuteNonQueryAsync(ct);
    }, token);
    public Task<bool> AttachBlobAsync(long account, long id, string hash, long size, CancellationToken token) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE attachments SET content_hash=$hash,size=$size,blob_state='cached' WHERE id=$id AND content_hash IS NULL AND message_id IN (SELECT m.id FROM messages m JOIN folders f ON f.id=m.folder_id WHERE f.account_id=$account)";
        command.Parameters.AddWithValue("$hash", hash); command.Parameters.AddWithValue("$size", size); command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$account", account);
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }, token);
}
