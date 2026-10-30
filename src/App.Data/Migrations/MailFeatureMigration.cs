using Microsoft.Data.Sqlite;

namespace App.Data.Migrations;

public sealed class MailFeatureMigration : ISchemaMigration
{
    public int Version => 3;
    public async Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = """
            -- The old application had no folder-policy editor; default folders now inherit their account policy.
            UPDATE folders SET sync_mode='inherit' WHERE sync_mode='window' AND window_days=90;
            CREATE INDEX ix_attachment_message_part ON attachments(message_id,part_id);
            CREATE INDEX ix_pending_account_state ON pending_ops(account_id,state,id);
            """;
        await command.ExecuteNonQueryAsync(token);
    }
}
