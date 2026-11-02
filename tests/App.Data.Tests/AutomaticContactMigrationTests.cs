using App.Core.Time;
using App.Data.Migrations;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;

namespace App.Data.Tests;

public sealed class AutomaticContactMigrationTests
{
    [Fact]
    public async Task PopulatedVersionSixUpgradePreservesUnknownProvenanceAndNormalizesWithoutBackfill()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "waraka-auto-upgrade-" + Guid.NewGuid().ToString("N"))); Directory.CreateDirectory(root); var factory = new SqliteConnectionFactory(Path.Combine(root, "mail.db"));
        try
        {
            var clock = new SystemAppClock(); await new SqliteDatabase(factory, new SchemaMigrationRunner(clock, [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration()])).InitializeAsync();
            await using (var c = await factory.OpenAsync()) { await using var cmd = c.CreateCommand(); cmd.CommandText = "INSERT INTO contacts(id,uid,display_name,is_local) VALUES(1,'old','Élodie',1); INSERT INTO contact_emails(contact_id,addr) VALUES(1,'ÉLODIE+tag@EXAMPLE.test'); INSERT INTO outbox(state) VALUES('sent');"; await cmd.ExecuteNonQueryAsync(); }
            await new SqliteDatabase(factory, new SchemaMigrationRunner(clock, [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration()])).InitializeAsync();
            await using var read = await factory.OpenAsync(); await using var check = read.CreateCommand(); check.CommandText = "SELECT origins||':'||reviewed||':'||is_local FROM contacts WHERE id=1"; Assert.Equal("0:0:1", await check.ExecuteScalarAsync()); check.CommandText = "SELECT normalized_addr FROM contact_emails"; Assert.Equal("élodie+tag@example.test", await check.ExecuteScalarAsync()); check.CommandText = "SELECT count(*) FROM contact_capture_jobs"; Assert.Equal(0L, await check.ExecuteScalarAsync()); Assert.Single(Directory.GetFiles(root, "*.pre-v6-*.backup"));
        }
        finally { SqliteConnection.ClearAllPools(); if (Path.GetDirectoryName(root) == Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) && Path.GetFileName(root).StartsWith("waraka-auto-upgrade-", StringComparison.Ordinal) && Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
