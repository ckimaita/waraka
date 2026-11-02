using Microsoft.Data.Sqlite;

namespace App.Data.Migrations;

public sealed class LocalWorkspaceMigration : ISchemaMigration
{
    public int Version => 6;
    public async Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        // Do not adopt historical unowned contacts as personal contacts.
        command.CommandText = "ALTER TABLE contacts ADD COLUMN is_local INTEGER NOT NULL DEFAULT 0 CHECK(is_local IN (0,1)); CREATE INDEX ix_contacts_local_name ON contacts(is_local,display_name COLLATE NOCASE);";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
