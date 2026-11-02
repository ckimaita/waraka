using App.Core.Time;
using App.Data.Migrations;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;

namespace App.Data.Tests;

public sealed class MailFeatureMigrationTests
{
    [Fact]
    public async Task PopulatedVersionTwoUpgradePreservesMailAndCustomPoliciesAndBacksUp()
    {
        var directory = Path.Combine(Path.GetTempPath(), "waraka-upgrade3-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "mail.db"); var factory = new SqliteConnectionFactory(path); var clock = new SystemAppClock();
        try
        {
            await new SqliteDatabase(factory, new SchemaMigrationRunner(clock, [new InitialSchemaMigration(), new MailIntegrityMigration()])).InitializeAsync();
            await using (var connection = await factory.OpenAsync())
            {
                await using var seed = connection.CreateCommand(); seed.CommandText = """
                    INSERT INTO accounts(id,display_name,kind,email,config_json,secret_ref,sync_policy_json,created_utc) VALUES(1,'test','imap','a@example.test','{}','ref','{}',0);
                    INSERT INTO folders(id,account_id,server_path,sync_mode,window_days) VALUES(1,1,'INBOX','window',90),(2,1,'Custom','window',30),(3,1,'Archive','full',90);
                    INSERT INTO messages(id,folder_id,subject) VALUES(1,1,'preserved');
                    INSERT INTO attachments(message_id,part_id,filename,type_group,direction,received_utc) VALUES(1,'mime:2','kept.pdf','pdf','received',0);
                    """; await seed.ExecuteNonQueryAsync();
            }
            await new SqliteDatabase(factory, new SchemaMigrationRunner(clock, [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration(), new ContactActivityMigration(), new CalendarRemindersMigration(), new LibraryExtractionMigration()])).InitializeAsync();
            Assert.Single(Directory.GetFiles(directory, "*.pre-v2-*.backup"));
            await using var upgraded = await factory.OpenAsync(); await using var check = upgraded.CreateCommand();
            check.CommandText = "SELECT group_concat(sync_mode,',') FROM (SELECT sync_mode FROM folders ORDER BY id)"; Assert.Equal("inherit,window,full", await check.ExecuteScalarAsync());
            check.CommandText = "SELECT filename FROM attachments"; Assert.Equal("kept.pdf", await check.ExecuteScalarAsync());
            check.CommandText = "SELECT count(*) FROM messages_fts WHERE messages_fts MATCH 'preserved'"; Assert.Equal(1L, await check.ExecuteScalarAsync());
            check.CommandText = "SELECT received_utc FROM messages WHERE id=1"; Assert.Equal(DBNull.Value, await check.ExecuteScalarAsync());
            check.CommandText = "SELECT provider_labels_json FROM messages WHERE id=1"; Assert.Equal(DBNull.Value, await check.ExecuteScalarAsync());
            check.CommandText = "SELECT max(version) FROM schema_migrations"; Assert.Equal(10L, await check.ExecuteScalarAsync());
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }
}
