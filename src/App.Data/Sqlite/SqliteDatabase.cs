using App.Data.Migrations;

namespace App.Data.Sqlite;

public sealed class SqliteDatabase(SqliteConnectionFactory connectionFactory, SchemaMigrationRunner migrationRunner)
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await migrationRunner.MigrateAsync(connection, cancellationToken);
    }
}
