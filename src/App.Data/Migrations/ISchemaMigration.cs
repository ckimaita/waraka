using Microsoft.Data.Sqlite;

namespace App.Data.Migrations;

public interface ISchemaMigration
{
    int Version { get; }
    Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken);
}
