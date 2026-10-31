using Microsoft.Data.Sqlite;

namespace App.Data.Migrations;

/// <summary>Keep server receipt time separate from the sender-supplied Date header.</summary>
public sealed class MessageReceivedMigration : ISchemaMigration
{
    public int Version => 4;
    public async Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "ALTER TABLE messages ADD COLUMN received_utc INTEGER;";
        await command.ExecuteNonQueryAsync(token);
    }
}
