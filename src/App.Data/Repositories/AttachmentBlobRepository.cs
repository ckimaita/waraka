using App.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class AttachmentBlobRepository(SqliteWriteQueue writeQueue, SqliteConnectionFactory connectionFactory)
{
	public Task PutAsync(string contentHash, byte[] data, CancellationToken cancellationToken = default) =>
		writeQueue.ExecuteAsync(async (connection, transaction, token) =>
		{
			await using var command = connection.CreateCommand();
			command.Transaction = transaction;
			command.CommandText = """
				INSERT INTO attachment_blobs(content_hash, data, refcount)
				VALUES ($hash, $data, 1)
				ON CONFLICT(content_hash) DO UPDATE SET refcount = attachment_blobs.refcount + 1;
				""";
			command.Parameters.AddWithValue("$hash", contentHash);
			command.Parameters.AddWithValue("$data", data);
			await command.ExecuteNonQueryAsync(token);
		}, cancellationToken);

	public async Task<byte[]?> GetAsync(string contentHash, CancellationToken cancellationToken = default)
	{
		await using var connection = await connectionFactory.OpenAsync(cancellationToken);
		await using var command = connection.CreateCommand();
		command.CommandText = "SELECT data FROM attachment_blobs WHERE content_hash = $hash;";
		command.Parameters.AddWithValue("$hash", contentHash);
		var result = await command.ExecuteScalarAsync(cancellationToken);
		return result is byte[] data ? data : null;
	}

	public Task ReleaseAsync(string contentHash, CancellationToken cancellationToken = default) =>
		writeQueue.ExecuteAsync(async (connection, transaction, token) =>
		{
			await using var command = connection.CreateCommand();
			command.Transaction = transaction;
			command.CommandText = """
				UPDATE attachment_blobs SET refcount = refcount - 1 WHERE content_hash = $hash;
				DELETE FROM attachment_blobs WHERE content_hash = $hash AND refcount <= 0;
				""";
			command.Parameters.AddWithValue("$hash", contentHash);
			await command.ExecuteNonQueryAsync(token);
		}, cancellationToken);
}
