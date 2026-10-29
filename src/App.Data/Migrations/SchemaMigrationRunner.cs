using App.Core.Time;
using Microsoft.Data.Sqlite;

namespace App.Data.Migrations;

public sealed class SchemaMigrationRunner(IAppClock clock, IEnumerable<ISchemaMigration> migrations)
{
    private readonly IReadOnlyList<ISchemaMigration> orderedMigrations = migrations.OrderBy(migration => migration.Version).ToArray();

    public async Task<int> MigrateAsync(SqliteConnection connection, CancellationToken cancellationToken = default)
    {
        await using (var schemaCommand = connection.CreateCommand())
        {
            schemaCommand.CommandText = "CREATE TABLE IF NOT EXISTS schema_migrations(version INTEGER PRIMARY KEY, applied_utc INTEGER NOT NULL);";
            await schemaCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        var currentVersion = await GetCurrentVersionAsync(connection, cancellationToken);
        var highestKnown = orderedMigrations.Count == 0 ? 0 : orderedMigrations[^1].Version;
        if (currentVersion > highestKnown) throw new InvalidOperationException("Database schema is newer than supported.");
        if (currentVersion > 0 && currentVersion < highestKnown && connection.DataSource != ":memory:")
        {
            var backupPath = connection.DataSource + $".pre-v{currentVersion}-{Guid.NewGuid():N}.backup";
            await using var backup = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backupPath, Pooling = false }.ToString());
            await backup.OpenAsync(cancellationToken);
            connection.BackupDatabase(backup);
        }
        foreach (var migration in orderedMigrations.Where(migration => migration.Version > currentVersion))
        {
            if (migration.Version != currentVersion + 1)
            {
                throw new InvalidOperationException($"Missing schema migration between versions {currentVersion} and {migration.Version}.");
            }

            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await migration.ApplyAsync(connection, transaction, cancellationToken);
            await using var appliedCommand = connection.CreateCommand();
            appliedCommand.Transaction = transaction;
            appliedCommand.CommandText = "INSERT INTO schema_migrations(version, applied_utc) VALUES ($version, $appliedUtc);";
            appliedCommand.Parameters.AddWithValue("$version", migration.Version);
            appliedCommand.Parameters.AddWithValue("$appliedUtc", clock.GetCurrentInstant().ToUnixTimeMilliseconds());
            await appliedCommand.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            currentVersion = migration.Version;
        }

        var highestKnownVersion = orderedMigrations.Count == 0 ? 0 : orderedMigrations[^1].Version;
        if (currentVersion > highestKnownVersion)
        {
            throw new InvalidOperationException($"Database schema version {currentVersion} is newer than this application supports ({highestKnownVersion}).");
        }

        return currentVersion;
    }

    private static async Task<int> GetCurrentVersionAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_migrations;";
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
    }
}
