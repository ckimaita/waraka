using App.Data.Models;
using App.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class MailReadRepository(SqliteWriteQueue writeQueue, SqliteConnectionFactory connectionFactory)
{
	public Task<long> UpsertMessageAsync(long folderId, string serverId, string? subject, string? fromAddress, string? fromName, long? dateUtc, long? size, int flags, bool hasAttachments, string bodyState, string? snippet, CancellationToken cancellationToken = default) =>
		writeQueue.ExecuteAsync(async (connection, transaction, token) =>
		{
			await using var command = connection.CreateCommand();
			command.Transaction = transaction;
			command.CommandText = """
				INSERT INTO messages(folder_id, server_id, subject, from_addr, from_name, date_utc, size, flags, has_attachments, body_state, snippet)
				VALUES ($folderId, $serverId, $subject, $fromAddress, $fromName, $dateUtc, $size, $flags, $hasAttachments, $bodyState, $snippet)
				ON CONFLICT(id) DO UPDATE SET subject = excluded.subject, from_addr = excluded.from_addr, from_name = excluded.from_name, date_utc = excluded.date_utc, size = excluded.size, flags = excluded.flags, has_attachments = excluded.has_attachments, body_state = excluded.body_state, snippet = excluded.snippet;
				SELECT last_insert_rowid();
				""";
			command.Parameters.AddWithValue("$folderId", folderId);
			command.Parameters.AddWithValue("$serverId", serverId);
			command.Parameters.AddWithValue("$subject", (object?)subject ?? DBNull.Value);
			command.Parameters.AddWithValue("$fromAddress", (object?)fromAddress ?? DBNull.Value);
			command.Parameters.AddWithValue("$fromName", (object?)fromName ?? DBNull.Value);
			command.Parameters.AddWithValue("$dateUtc", (object?)dateUtc ?? DBNull.Value);
			command.Parameters.AddWithValue("$size", (object?)size ?? DBNull.Value);
			command.Parameters.AddWithValue("$flags", flags);
			command.Parameters.AddWithValue("$hasAttachments", hasAttachments ? 1 : 0);
			command.Parameters.AddWithValue("$bodyState", bodyState);
			command.Parameters.AddWithValue("$snippet", (object?)snippet ?? DBNull.Value);
			var id = Convert.ToInt64(await command.ExecuteScalarAsync(token));
			await using var fts = connection.CreateCommand();
			fts.Transaction = transaction;
			fts.CommandText = "INSERT INTO messages_fts(rowid, subject, from_text, body, attachment_names) VALUES ($id, $subject, $fromAddress, $snippet, '') ON CONFLICT(rowid) DO UPDATE SET subject = excluded.subject, from_text = excluded.from_text, body = excluded.body;";
			fts.Parameters.AddWithValue("$id", id);
			fts.Parameters.AddWithValue("$subject", (object?)subject ?? DBNull.Value);
			fts.Parameters.AddWithValue("$fromAddress", (object?)fromAddress ?? DBNull.Value);
			fts.Parameters.AddWithValue("$snippet", (object?)snippet ?? DBNull.Value);
			await fts.ExecuteNonQueryAsync(token);
			return id;
		}, cancellationToken);

	public Task SaveBodyAsync(long messageId, string? textBody, string? htmlBody, string? sanitizedHtml, string? rawHeaders, CancellationToken cancellationToken = default) =>
		writeQueue.ExecuteAsync(async (connection, transaction, token) =>
		{
			await using var command = connection.CreateCommand();
			command.Transaction = transaction;
			command.CommandText = "INSERT INTO message_bodies(message_id, text_body, html_body, sanitized_html, raw_headers) VALUES ($messageId, $textBody, $htmlBody, $sanitizedHtml, $rawHeaders) ON CONFLICT(message_id) DO UPDATE SET text_body = excluded.text_body, html_body = excluded.html_body, sanitized_html = excluded.sanitized_html, raw_headers = excluded.raw_headers; UPDATE messages SET body_state = 'cached', snippet = COALESCE($textBody, snippet) WHERE id = $messageId;";
			command.Parameters.AddWithValue("$messageId", messageId);
			command.Parameters.AddWithValue("$textBody", (object?)textBody ?? DBNull.Value);
			command.Parameters.AddWithValue("$htmlBody", (object?)htmlBody ?? DBNull.Value);
			command.Parameters.AddWithValue("$sanitizedHtml", (object?)sanitizedHtml ?? DBNull.Value);
			command.Parameters.AddWithValue("$rawHeaders", (object?)rawHeaders ?? DBNull.Value);
			await command.ExecuteNonQueryAsync(token);
		}, cancellationToken);

	public async Task<MailMessageBodyRecord?> GetBodyAsync(long messageId, CancellationToken cancellationToken = default)
	{
		await using var connection = await connectionFactory.OpenAsync(cancellationToken);
		await using var command = connection.CreateCommand();
		command.CommandText = "SELECT message_id, text_body, html_body, sanitized_html, raw_headers FROM message_bodies WHERE message_id = $messageId;";
		command.Parameters.AddWithValue("$messageId", messageId);
		await using var reader = await command.ExecuteReaderAsync(cancellationToken);
		return await reader.ReadAsync(cancellationToken) ? new(reader.GetInt64(0), NullableString(reader, 1), NullableString(reader, 2), NullableString(reader, 3), NullableString(reader, 4)) : null;
	}

	private static string? NullableString(Microsoft.Data.Sqlite.SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
}
