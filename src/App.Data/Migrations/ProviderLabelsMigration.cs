using Microsoft.Data.Sqlite;

namespace App.Data.Migrations;

public sealed class ProviderLabelsMigration : ISchemaMigration
{
    public int Version => 5;
    public async Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "ALTER TABLE messages ADD COLUMN provider_labels_json TEXT;";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
