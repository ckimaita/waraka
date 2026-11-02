using App.Data.Models;
using App.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class MailReadRepository(SqliteWriteQueue writeQueue, SqliteConnectionFactory connectionFactory)
{
    public async Task<IReadOnlySet<string>> GetKnownServerIdsAsync(long folderId, CancellationToken token)
    {
        await using var connection = await connectionFactory.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT server_id FROM messages WHERE folder_id=$folder AND server_id IS NOT NULL"; command.Parameters.AddWithValue("$folder", folderId);
        await using var reader = await command.ExecuteReaderAsync(token); var result = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(token)) result.Add(reader.GetString(0)); return result;
    }
    public Task<long> UpsertMessageAsync(long folderId, string serverId, string? subject, string? fromAddress, string? fromName, long? dateUtc, long? size, int flags, bool hasAttachments, string bodyState, string? snippet, CancellationToken cancellationToken = default, long? receivedUtc = null, IReadOnlyList<string>? providerLabels = null, App.Core.Contacts.ContactCaptureFacts? captureFacts = null, IReadOnlyList<string>? to = null, IReadOnlyList<string>? cc = null) =>
        writeQueue.ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
				INSERT INTO messages(folder_id, server_id, subject, from_addr, from_name, date_utc, size, flags, has_attachments, body_state, snippet, received_utc, provider_labels_json,contact_capture_facts,from_normalized)
				VALUES ($folderId, $serverId, $subject, $fromAddress, $fromName, $dateUtc, $size, $flags, $hasAttachments, $bodyState, $snippet, $received, $labels,$capture,$normalized)
				ON CONFLICT(folder_id, server_id) DO UPDATE SET from_normalized=excluded.from_normalized,contact_capture_facts=COALESCE(excluded.contact_capture_facts,messages.contact_capture_facts), provider_labels_json = excluded.provider_labels_json, subject = excluded.subject, from_addr = excluded.from_addr, from_name = excluded.from_name, date_utc = excluded.date_utc, size = excluded.size, received_utc = COALESCE(excluded.received_utc, messages.received_utc), flags = CASE WHEN EXISTS(SELECT 1 FROM pending_ops p WHERE p.state='pending' AND p.kind='flag' AND p.target=excluded.server_id AND p.account_id=(SELECT account_id FROM folders WHERE id=excluded.folder_id)) THEN messages.flags ELSE excluded.flags END, has_attachments = CASE WHEN EXISTS(SELECT 1 FROM attachments WHERE message_id=messages.id) THEN 1 ELSE excluded.has_attachments END, body_state = messages.body_state, snippet = COALESCE(excluded.snippet, messages.snippet);
				SELECT id FROM messages WHERE folder_id=$folderId AND server_id=$serverId;
				""";
            command.Parameters.AddWithValue("$folderId", folderId);
            command.Parameters.AddWithValue("$serverId", serverId);
            command.Parameters.AddWithValue("$subject", (object?)subject ?? DBNull.Value);
            command.Parameters.AddWithValue("$normalized", fromAddress is null ? DBNull.Value : App.Core.Contacts.AutomaticContactPolicy.Normalize(fromAddress));
            command.Parameters.AddWithValue("$fromAddress", (object?)fromAddress ?? DBNull.Value);
            command.Parameters.AddWithValue("$fromName", (object?)fromName ?? DBNull.Value);
            if (providerLabels is { } labels && (labels.Count > 1000 || labels.Any(label => label is null || label.Length > 512))) throw new ArgumentException("Invalid provider label metadata.");
            var labelJson = providerLabels is null ? null : System.Text.Json.JsonSerializer.Serialize(providerLabels);
            if (labelJson?.Length > 65536) throw new ArgumentException("Provider label metadata exceeds limits.");
            command.Parameters.AddWithValue("$capture", captureFacts is null ? DBNull.Value : System.Text.Json.JsonSerializer.Serialize(captureFacts));
            command.Parameters.AddWithValue("$labels", (object?)labelJson ?? DBNull.Value);
            command.Parameters.AddWithValue("$received", (object?)receivedUtc ?? DBNull.Value);
            command.Parameters.AddWithValue("$dateUtc", (object?)dateUtc ?? DBNull.Value);
            command.Parameters.AddWithValue("$size", (object?)size ?? DBNull.Value);
            command.Parameters.AddWithValue("$flags", flags);
            command.Parameters.AddWithValue("$hasAttachments", hasAttachments ? 1 : 0);
            command.Parameters.AddWithValue("$bodyState", bodyState);
            command.Parameters.AddWithValue("$snippet", (object?)snippet ?? DBNull.Value);
            var id = Convert.ToInt64(await command.ExecuteScalarAsync(token));
            await StoreRecipientsAsync(connection, transaction, id, to, cc, token);
            return id;
        }, cancellationToken);

    public Task SaveBodyAsync(long messageId, string? textBody, string? htmlBody, string? sanitizedHtml, string? rawHeaders, CancellationToken cancellationToken = default, App.Core.Security.SmimeState smime = App.Core.Security.SmimeState.None, IReadOnlyList<App.Core.Library.StructuredMailData>? structuredData = null, string? structuredStatus = null, string? documentCulture = null) =>
        writeQueue.ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO message_bodies(message_id, text_body, html_body, sanitized_html, raw_headers,library_hash,library_eligible,library_data,library_data_status,library_culture) VALUES ($messageId, $textBody, $htmlBody, $sanitizedHtml, $rawHeaders,$libraryHash,$libraryEligible,$libraryData,$libraryStatus,$libraryCulture) ON CONFLICT(message_id) DO UPDATE SET text_body = excluded.text_body, html_body = excluded.html_body, sanitized_html = excluded.sanitized_html, raw_headers = excluded.raw_headers,library_hash=excluded.library_hash,library_eligible=excluded.library_eligible,library_data=excluded.library_data,library_data_status=excluded.library_data_status,library_culture=excluded.library_culture; UPDATE messages SET smime_state=$smime, body_state = 'cached', snippet = COALESCE($textBody, snippet) WHERE id = $messageId;";
            command.Parameters.AddWithValue("$messageId", messageId);
            command.Parameters.AddWithValue("$textBody", (object?)textBody ?? DBNull.Value);
            command.Parameters.AddWithValue("$htmlBody", (object?)htmlBody ?? DBNull.Value);
            command.Parameters.AddWithValue("$sanitizedHtml", (object?)sanitizedHtml ?? DBNull.Value);
            command.Parameters.AddWithValue("$rawHeaders", (object?)rawHeaders ?? DBNull.Value);
            if (structuredData is not null && (structuredData.Count > 32 || structuredData.Sum(s => (long)s.Content.Length) > 262144)) { structuredData = null; structuredStatus = "limited"; }
            var libraryData = structuredData is null ? null : App.Data.Library.LibraryJson.Write(structuredData); var libraryPolicy = App.Data.Library.LibraryBodyPolicy.Classify(textBody, htmlBody, libraryData, rawHeaders, smime, structuredStatus ?? (structuredData is null ? "unknown" : "known"));
            command.Parameters.AddWithValue("$libraryHash", (object?)libraryPolicy.Hash ?? DBNull.Value); command.Parameters.AddWithValue("$libraryEligible", libraryPolicy.Eligible ? 1 : 0); command.Parameters.AddWithValue("$libraryData", libraryPolicy.Eligible ? (object?)libraryData ?? DBNull.Value : DBNull.Value); command.Parameters.AddWithValue("$libraryStatus", libraryPolicy.Status); command.Parameters.AddWithValue("$libraryCulture", documentCulture is { Length: <= 64 } ? (object)documentCulture : DBNull.Value);
            command.Parameters.AddWithValue("$smime", smime.ToString());
            await command.ExecuteNonQueryAsync(token);
            if (rawHeaders is { Length: <= 65536 })
            {
                try { var context = System.Text.Json.JsonSerializer.Deserialize<App.Core.Providers.MailReplyContext>(rawHeaders); if (context is not null) await StoreRecipientsAsync(connection, transaction, messageId, context.To, context.Cc, token); } catch (System.Text.Json.JsonException) { }
            }
        }, cancellationToken);

    internal static async Task StoreRecipientsAsync(Microsoft.Data.Sqlite.SqliteConnection connection, Microsoft.Data.Sqlite.SqliteTransaction transaction, long id, IReadOnlyList<string>? to, IReadOnlyList<string>? cc, CancellationToken token)
    {
        if (to is null && cc is null) return;
        if ((to?.Count ?? 0) + (cc?.Count ?? 0) > 512) return;
        await using var cmd = connection.CreateCommand(); cmd.Transaction = transaction;
        foreach (var entry in new[] { (Kind: "to", Values: to), (Kind: "cc", Values: cc) })
        {
            if (entry.Values is null) continue;
            cmd.Parameters.Clear(); cmd.CommandText = "DELETE FROM message_recipients WHERE message_id=$message AND kind=$kind"; cmd.Parameters.AddWithValue("$message", id); cmd.Parameters.AddWithValue("$kind", entry.Kind); await cmd.ExecuteNonQueryAsync(token);
            foreach (var address in entry.Values.Where(a => a is { Length: > 0 and <= 320 } && !a.Any(char.IsControl) && LocalContactStore.ValidAddress(a)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                cmd.Parameters.Clear(); cmd.CommandText = "INSERT INTO message_recipients(message_id,kind,addr,normalized_addr) VALUES($message,$kind,$address,$normalized)"; cmd.Parameters.AddWithValue("$message", id); cmd.Parameters.AddWithValue("$kind", entry.Kind); cmd.Parameters.AddWithValue("$address", address); cmd.Parameters.AddWithValue("$normalized", App.Core.Contacts.AutomaticContactPolicy.Normalize(address)); await cmd.ExecuteNonQueryAsync(token);
            }
        }
    }
    public async Task<MailMessageBodyRecord?> GetBodyAsync(long messageId, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT b.message_id, b.text_body, b.html_body, b.sanitized_html, b.raw_headers, m.smime_state FROM message_bodies b JOIN messages m ON m.id=b.message_id WHERE b.message_id = $messageId;";
        command.Parameters.AddWithValue("$messageId", messageId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? new(reader.GetInt64(0), NullableString(reader, 1), NullableString(reader, 2), NullableString(reader, 3), NullableString(reader, 4), Enum.TryParse<App.Core.Security.SmimeState>(NullableString(reader, 5), out var state) ? state : App.Core.Security.SmimeState.None) : null;
    }

    public Task ReconcileServerMessagesAsync(long folderId, IReadOnlySet<string> serverIds, CancellationToken token = default) => writeQueue.ExecuteAsync(async (connection, transaction, ct) =>
    {
        var deleted = new List<long>();
        await using (var query = connection.CreateCommand())
        {
            query.Transaction = transaction; query.CommandText = "SELECT id,server_id FROM messages WHERE folder_id=$folder AND server_id IS NOT NULL"; query.Parameters.AddWithValue("$folder", folderId);
            await using var reader = await query.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) if (!serverIds.Contains(reader.GetString(1))) deleted.Add(reader.GetInt64(0));
        }
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "DELETE FROM messages WHERE id=$id"; var parameter = command.Parameters.Add("$id", Microsoft.Data.Sqlite.SqliteType.Integer);
        foreach (var id in deleted) { parameter.Value = id; await command.ExecuteNonQueryAsync(ct); }
    }, token);

    private static string? NullableString(Microsoft.Data.Sqlite.SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
}
