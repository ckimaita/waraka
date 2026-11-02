using App.Core.Time;
using App.Data.Migrations;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;
namespace App.Data.Tests;

public sealed class CalendarReminderMigrationTests
{
    [Fact]
    public async Task UpgradePreservesAccountRetriesAndAllowsGlobalLocalJobs()
    {
        var path = Path.Combine(Path.GetTempPath(), "waraka-reminder-upgrade-" + Guid.NewGuid().ToString("N") + ".db"); var factory = new SqliteConnectionFactory(path);
        try
        {
            ISchemaMigration[] previous = [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration(), new ContactActivityMigration()]; var clock = new SystemAppClock(); await new SqliteDatabase(factory, new SchemaMigrationRunner(clock, previous)).InitializeAsync();
            await using (var c = await factory.OpenAsync()) { await using var cmd = c.CreateCommand(); cmd.CommandText = "INSERT INTO accounts(id,display_name,kind,email,config_json,secret_ref,sync_policy_json,created_utc) VALUES(1,'Fixture','imap','fixture@example.test','{}','fixture','{}',0); INSERT INTO job_failures VALUES('account:1',1,2,123,'Network');"; await cmd.ExecuteNonQueryAsync(); }
            await new SqliteDatabase(factory, new SchemaMigrationRunner(clock, [.. previous, new CalendarRemindersMigration()])).InitializeAsync();
            await using var read = await factory.OpenAsync(); await using var check = read.CreateCommand(); check.CommandText = "SELECT attempts FROM job_failures WHERE job_key='account:1'"; Assert.Equal(2L, await check.ExecuteScalarAsync()); check.CommandText = "INSERT INTO job_failures VALUES('calendar.reminders',NULL,1,456,'Local'); DELETE FROM accounts WHERE id=1; SELECT count(*) FROM job_failures"; Assert.Equal(1L, await check.ExecuteScalarAsync()); check.CommandText = "PRAGMA foreign_key_check"; Assert.Null(await check.ExecuteScalarAsync());
        }
        finally { SqliteConnection.ClearAllPools(); foreach (var suffix in new[] { "", "-wal", "-shm" }) if (File.Exists(path + suffix)) File.Delete(path + suffix); var parent = Path.GetDirectoryName(path)!; foreach (var backup in Directory.GetFiles(parent, Path.GetFileName(path) + ".pre-*.bak")) File.Delete(backup); }
    }
}
