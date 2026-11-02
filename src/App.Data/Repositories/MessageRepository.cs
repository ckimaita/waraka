using App.Data.Models;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class MessageRepository(SqliteWriteQueue writeQueue, SqliteConnectionFactory connectionFactory)
{
    public Task<long> AddAsync(
        long folderId,
        string? subject,
        string? fromAddress,
        string? fromName,
        long? dateUtc,
        long? size,
        int flags,
        bool hasAttachments,
        string bodyState,
        string? snippet,
        CancellationToken cancellationToken = default) =>
        writeQueue.ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
				INSERT INTO messages(folder_id, subject, from_addr, from_name, date_utc, size, flags, has_attachments, body_state, snippet,from_normalized)
				VALUES ($folderId, $subject, $fromAddress, $fromName, $dateUtc, $size, $flags, $hasAttachments, $bodyState, $snippet,$normalized);
				SELECT last_insert_rowid();
				""";
            command.Parameters.AddWithValue("$folderId", folderId);
            command.Parameters.AddWithValue("$subject", (object?)subject ?? DBNull.Value);
            command.Parameters.AddWithValue("$normalized", fromAddress is null ? DBNull.Value : App.Core.Contacts.AutomaticContactPolicy.Normalize(fromAddress));
            command.Parameters.AddWithValue("$fromAddress", (object?)fromAddress ?? DBNull.Value);
            command.Parameters.AddWithValue("$fromName", (object?)fromName ?? DBNull.Value);
            command.Parameters.AddWithValue("$dateUtc", (object?)dateUtc ?? DBNull.Value);
            command.Parameters.AddWithValue("$size", (object?)size ?? DBNull.Value);
            command.Parameters.AddWithValue("$flags", flags);
            command.Parameters.AddWithValue("$hasAttachments", hasAttachments ? 1 : 0);
            command.Parameters.AddWithValue("$bodyState", bodyState);
            command.Parameters.AddWithValue("$snippet", (object?)snippet ?? DBNull.Value);
            var id = Convert.ToInt64(await command.ExecuteScalarAsync(token));

            return id;
        }, cancellationToken);

    public async Task<IReadOnlyList<MessageListItem>> GetByFolderAsync(long folderId, int limit = 50, CancellationToken cancellationToken = default, int offset = 0)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
			SELECT id, folder_id, subject, from_addr, from_name, date_utc, size,
			       flags, has_attachments, body_state, snippet, received_utc, provider_labels_json
			FROM messages
			WHERE folder_id = $folderId
			ORDER BY date_utc DESC
			LIMIT $limit OFFSET $offset;
			""";
        command.Parameters.AddWithValue("$folderId", folderId);
        command.Parameters.AddWithValue("$limit", limit);
        command.Parameters.AddWithValue("$offset", offset);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var messages = new List<MessageListItem>();
        while (await reader.ReadAsync(cancellationToken))
        {
            messages.Add(new MessageListItem(
                reader.GetInt64(0), reader.GetInt64(1), GetNullableString(reader, 2), GetNullableString(reader, 3),
                GetNullableString(reader, 4), GetNullableInt64(reader, 5), GetNullableInt64(reader, 6), reader.GetInt32(7),
                reader.GetInt32(8) != 0, reader.GetString(9), GetNullableString(reader, 10), GetNullableInt64(reader, 11), ReadLabels(reader, 12)));
        }

        return messages;
    }
    public async Task<IReadOnlyList<MessageListItem>> QueryFolderAsync(long folderId, App.Core.Mail.MailQuery query, int limit, int offset, CancellationToken token = default)
    {
        if (limit is < 1 or > 500 || offset < 0) throw new ArgumentOutOfRangeException(nameof(limit));
        var order = query.Sort switch
        {
            App.Core.Mail.MailSort.DateOldest => "COALESCE(received_utc,date_utc) ASC",
            App.Core.Mail.MailSort.SenderDescending => "from_addr COLLATE NOCASE DESC",
            App.Core.Mail.MailSort.SubjectDescending => "subject COLLATE NOCASE DESC",
            App.Core.Mail.MailSort.SizeSmallest => "size ASC",
            App.Core.Mail.MailSort.Sender => "from_addr COLLATE NOCASE ASC",
            App.Core.Mail.MailSort.Subject => "subject COLLATE NOCASE ASC",
            App.Core.Mail.MailSort.Size => "size DESC",
            _ => "COALESCE(received_utc,date_utc) DESC"
        };
        await using var connection = await connectionFactory.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id,folder_id,subject,from_addr,from_name,date_utc,size,flags,has_attachments,body_state,snippet,received_utc,provider_labels_json
            FROM messages WHERE folder_id=$folder
            AND ($text IS NULL OR id IN (SELECT rowid FROM messages_fts WHERE messages_fts MATCH $text))
            AND ($sender IS NULL OR instr(lower(COALESCE(from_addr,'') || ' ' || COALESCE(from_name,'')),lower($sender))>0)
            AND ($from IS NULL OR COALESCE(received_utc,date_utc) >= $from) AND ($before IS NULL OR COALESCE(received_utc,date_utc) < $before)
            AND ($attachments=0 OR has_attachments=1)
            ORDER BY
            """ + " " + (query.UnreadFirst ? "(flags & 1) ASC," : "") + order + ",id DESC LIMIT $limit OFFSET $offset";
        command.Parameters.AddWithValue("$folder", folderId);
        command.Parameters.AddWithValue("$text", string.IsNullOrWhiteSpace(query.Text) ? DBNull.Value : query.Text);
        command.Parameters.AddWithValue("$sender", string.IsNullOrWhiteSpace(query.Sender) ? DBNull.Value : query.Sender);
        command.Parameters.AddWithValue("$from", (object?)query.From?.ToUnixTimeMilliseconds() ?? DBNull.Value);
        command.Parameters.AddWithValue("$before", (object?)query.Before?.ToUnixTimeMilliseconds() ?? DBNull.Value);
        command.Parameters.AddWithValue("$attachments", query.HasAttachment ? 1 : 0);
        command.Parameters.AddWithValue("$limit", limit); command.Parameters.AddWithValue("$offset", offset);
        await using var reader = await command.ExecuteReaderAsync(token);
        var result = new List<MessageListItem>();
        while (await reader.ReadAsync(token)) result.Add(new(reader.GetInt64(0), reader.GetInt64(1), GetNullableString(reader, 2), GetNullableString(reader, 3), GetNullableString(reader, 4), GetNullableInt64(reader, 5), GetNullableInt64(reader, 6), reader.GetInt32(7), reader.GetInt32(8) != 0, reader.GetString(9), GetNullableString(reader, 10), GetNullableInt64(reader, 11), ReadLabels(reader, 12)));
        return result;
    }

    public async Task<MessageListItem?> FindForAccountAsync(long accountId, long id, CancellationToken token = default)
    {
        await using var connection = await connectionFactory.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT m.id,m.folder_id,m.subject,m.from_addr,m.from_name,m.date_utc,m.size,m.flags,m.has_attachments,m.body_state,m.snippet,m.received_utc,m.provider_labels_json FROM messages m JOIN folders f ON f.id=m.folder_id WHERE m.id=$id AND f.account_id=$account";
        command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$account", accountId); await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? new(reader.GetInt64(0), reader.GetInt64(1), GetNullableString(reader, 2), GetNullableString(reader, 3), GetNullableString(reader, 4), GetNullableInt64(reader, 5), GetNullableInt64(reader, 6), reader.GetInt32(7), reader.GetInt32(8) != 0, reader.GetString(9), GetNullableString(reader, 10), GetNullableInt64(reader, 11), ReadLabels(reader, 12)) : null;
    }

    public async Task<IReadOnlyList<MessageListItem>> SearchAsync(string query, int limit = 100, CancellationToken cancellationToken = default, long? accountId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        if (limit is < 1 or > 1000)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
			SELECT m.id, m.folder_id, m.subject, m.from_addr, m.from_name, m.date_utc, m.size,
				   m.flags, m.has_attachments, m.body_state, m.snippet, m.received_utc, m.provider_labels_json
			FROM messages_fts f
			INNER JOIN messages m ON m.id = f.rowid
			WHERE messages_fts MATCH $query AND ($accountId IS NULL OR m.folder_id IN (SELECT id FROM folders WHERE account_id=$accountId))
			ORDER BY m.date_utc DESC
			LIMIT $limit;
			""";
        command.Parameters.AddWithValue("$query", query);
        command.Parameters.AddWithValue("$accountId", (object?)accountId ?? DBNull.Value);
        command.Parameters.AddWithValue("$limit", limit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var messages = new List<MessageListItem>();
        while (await reader.ReadAsync(cancellationToken))
        {
            messages.Add(new MessageListItem(
                reader.GetInt64(0), reader.GetInt64(1), GetNullableString(reader, 2), GetNullableString(reader, 3),
                GetNullableString(reader, 4), GetNullableInt64(reader, 5), GetNullableInt64(reader, 6), reader.GetInt32(7),
                reader.GetInt32(8) != 0, reader.GetString(9), GetNullableString(reader, 10), GetNullableInt64(reader, 11), ReadLabels(reader, 12)));
        }

        return messages;
    }

    private static IReadOnlyList<string>? ReadLabels(SqliteDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal)) return null;
        var json = reader.GetString(ordinal); if (json.Length > 65536) return null;
        try
        {
            var labels = System.Text.Json.JsonSerializer.Deserialize<string[]>(json);
            return labels is { Length: <= 1000 } && labels.All(label => label is not null && label.Length <= 512) ? labels : null;
        }
        catch (System.Text.Json.JsonException) { return null; }
    }
    private static string? GetNullableString(SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    private static long? GetNullableInt64(SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetInt64(ordinal);
}
