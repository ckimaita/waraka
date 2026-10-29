using System.Security.Cryptography;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class AttachmentBlobRepository(SqliteWriteQueue writes, SqliteConnectionFactory connections, long maximumAttachmentBytes = 104857600)
{
    public long MaximumAttachmentBytes { get; } = maximumAttachmentBytes > 0 ? maximumAttachmentBytes : throw new ArgumentOutOfRangeException(nameof(maximumAttachmentBytes));

    public Task PutAsync(string contentHash, byte[] data, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(contentHash, Convert.ToHexStringLower(SHA256.HashData(data)), StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Attachment hash mismatch.", nameof(contentHash));
        return StoreAsync(new MemoryStream(data, false), data.LongLength, cancellationToken);
    }

    public Task<string> StoreAsync(Stream source, long length, CancellationToken cancellationToken = default)
    {
        if (length < 0 || length > MaximumAttachmentBytes) throw new ArgumentOutOfRangeException(nameof(length));
        return writes.ExecuteAsync(async (connection, transaction, token) =>
        {
            var temporary = "pending:" + Guid.NewGuid().ToString("N");
            await using var insert = connection.CreateCommand(); insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO attachment_blobs(content_hash,data,refcount) VALUES($key,zeroblob($length),1);SELECT last_insert_rowid();";
            insert.Parameters.AddWithValue("$key", temporary); insert.Parameters.AddWithValue("$length", length);
            var row = (long)(await insert.ExecuteScalarAsync(token))!;
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var blob = new SqliteBlob(connection, "attachment_blobs", "data", row, false))
            {
                var buffer = new byte[65536]; long remaining = length;
                while (remaining > 0)
                {
                    var read = await source.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), token);
                    if (read == 0) throw new EndOfStreamException();
                    hasher.AppendData(buffer, 0, read); await blob.WriteAsync(buffer.AsMemory(0, read), token); remaining -= read;
                }
                if (await source.ReadAsync(buffer.AsMemory(0, 1), token) != 0) throw new InvalidDataException("Attachment length mismatch.");
            }
            var hash = Convert.ToHexStringLower(hasher.GetHashAndReset());
            await using var deduplicate = connection.CreateCommand(); deduplicate.Transaction = transaction;
            deduplicate.CommandText = "SELECT count(*) FROM attachment_blobs WHERE content_hash=$hash"; deduplicate.Parameters.AddWithValue("$hash", hash);
            var existing = (long)(await deduplicate.ExecuteScalarAsync(token))! > 0;
            deduplicate.Parameters.AddWithValue("$temporary", temporary);
            deduplicate.CommandText = existing
                ? "UPDATE attachment_blobs SET refcount=refcount+1 WHERE content_hash=$hash;DELETE FROM attachment_blobs WHERE content_hash=$temporary"
                : "UPDATE attachment_blobs SET content_hash=$hash WHERE content_hash=$temporary";
            await deduplicate.ExecuteNonQueryAsync(token); return hash;
        }, cancellationToken);
    }

    public Task CopyToAsync(string hash, Stream destination, CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        await using var connection = await connections.OpenAsync(cancellationToken); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT rowid,length(data) FROM attachment_blobs WHERE content_hash=$hash"; command.Parameters.AddWithValue("$hash", hash);
        long row, length;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken)) throw new FileNotFoundException(); row = reader.GetInt64(0); length = reader.GetInt64(1);
        }
        if (length > MaximumAttachmentBytes) throw new InvalidDataException("Attachment exceeds storage limit.");
        using var blob = new SqliteBlob(connection, "attachment_blobs", "data", row, true);
        await blob.CopyToAsync(destination, 65536, cancellationToken);
    }, cancellationToken);

    public async Task<byte[]?> GetAsync(string hash, CancellationToken cancellationToken = default)
    {
        using var stream = new MemoryStream();
        try { await CopyToAsync(hash, stream, cancellationToken); return stream.ToArray(); }
        catch (FileNotFoundException) { return null; }
    }

    public Task ReleaseAsync(string contentHash, CancellationToken cancellationToken = default) => writes.ExecuteAsync(async (connection, transaction, token) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE attachment_blobs SET refcount=refcount-1 WHERE content_hash=$hash;DELETE FROM attachment_blobs WHERE content_hash=$hash AND refcount<=0;DELETE FROM attachment_thumbs WHERE content_hash=$hash AND NOT EXISTS(SELECT 1 FROM attachment_blobs WHERE content_hash=$hash)";
        command.Parameters.AddWithValue("$hash", contentHash); await command.ExecuteNonQueryAsync(token);
    }, cancellationToken);
}
