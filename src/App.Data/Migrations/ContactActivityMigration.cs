using Microsoft.Data.Sqlite;
using App.Core.Contacts;
namespace App.Data.Migrations;

public sealed class ContactActivityMigration : ISchemaMigration
{
    public int Version => 8;
    public async Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand(); cmd.Transaction = transaction;
        cmd.CommandText = "ALTER TABLE messages ADD COLUMN from_normalized TEXT; ALTER TABLE message_recipients ADD COLUMN normalized_addr TEXT; CREATE INDEX ix_message_sender_normalized ON messages(from_normalized,folder_id); CREATE INDEX ix_recipient_normalized ON message_recipients(normalized_addr,message_id); CREATE INDEX ix_recipient_message ON message_recipients(message_id);";
        await cmd.ExecuteNonQueryAsync(cancellationToken);
        long after = 0;
        while (true)
        {
            cmd.Parameters.Clear(); cmd.CommandText = "SELECT id,from_addr FROM messages WHERE id>$after ORDER BY id LIMIT 1000"; cmd.Parameters.AddWithValue("$after", after); var rows = new List<(long Id, string? Address)>();
            await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken)) while (await reader.ReadAsync(cancellationToken)) rows.Add((reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetString(1)));
            if (rows.Count == 0) break;
            foreach (var row in rows) { cmd.Parameters.Clear(); cmd.CommandText = "UPDATE messages SET from_normalized=$address WHERE id=$id"; cmd.Parameters.AddWithValue("$id", row.Id); cmd.Parameters.AddWithValue("$address", row.Address is null ? DBNull.Value : AutomaticContactPolicy.Normalize(row.Address)); await cmd.ExecuteNonQueryAsync(cancellationToken); }
            after = rows[^1].Id;
        }
        after = 0;
        while (true)
        {
            cmd.Parameters.Clear(); cmd.CommandText = "SELECT message_id,raw_headers FROM message_bodies WHERE message_id>$after AND length(raw_headers)<=65536 ORDER BY message_id LIMIT 250"; cmd.Parameters.AddWithValue("$after", after); var bodies = new List<(long Id, string? Headers)>();
            await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken)) while (await reader.ReadAsync(cancellationToken)) bodies.Add((reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetString(1)));
            if (bodies.Count == 0) break;
            foreach (var body in bodies)
            {
                try { var context = System.Text.Json.JsonSerializer.Deserialize<App.Core.Providers.MailReplyContext>(body.Headers ?? "null"); if (context is not null) await Repositories.MailReadRepository.StoreRecipientsAsync(connection, transaction, body.Id, context.To, context.Cc, cancellationToken); } catch (System.Text.Json.JsonException) { }
            }
            after = bodies[^1].Id;
        }
        // Normalize retained recipient metadata without creating any contacts.
        after = 0;
        while (true)
        {
            cmd.Parameters.Clear(); cmd.CommandText = "SELECT rowid,addr FROM message_recipients WHERE rowid>$after ORDER BY rowid LIMIT 1000"; cmd.Parameters.AddWithValue("$after", after); var rows = new List<(long Id, string Address)>();
            await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken)) while (await reader.ReadAsync(cancellationToken)) rows.Add((reader.GetInt64(0), reader.GetString(1)));
            if (rows.Count == 0) break;
            foreach (var row in rows) { cmd.Parameters.Clear(); cmd.CommandText = "UPDATE message_recipients SET normalized_addr=$address WHERE rowid=$id"; cmd.Parameters.AddWithValue("$id", row.Id); cmd.Parameters.AddWithValue("$address", AutomaticContactPolicy.Normalize(row.Address)); await cmd.ExecuteNonQueryAsync(cancellationToken); }
            after = rows[^1].Id;
        }
    }
}
