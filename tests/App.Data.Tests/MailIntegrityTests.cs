using App.Core.Time;
using App.Data.Migrations;
using App.Data.Repositories;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;

namespace App.Data.Tests;

public sealed class MailIntegrityTests
{
    [Fact]
    public async Task UpgradePreservesMailAndMaintainsSearchAcrossBodyAttachmentAndDeletion()
    {
        var directory = Path.Combine(Path.GetTempPath(), "waraka-integrity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "mail.db");
            var connections = new SqliteConnectionFactory(path);
            var clock = new SystemAppClock();
            await new SqliteDatabase(connections, new SchemaMigrationRunner(clock, [new InitialSchemaMigration()])).InitializeAsync();
            await using (var connection = await connections.OpenAsync())
            {
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    INSERT INTO accounts VALUES(1,'Account','imap','example@example.test','{}','secret','{}',0);
                    INSERT INTO folders(id,account_id,server_path) VALUES(1,1,'Projects/Nested');
                    INSERT INTO messages(id,folder_id,server_id,subject) VALUES(1,1,'server:1','Original');
                    INSERT INTO messages(id,folder_id,server_id,subject) VALUES(2,1,'server:1','Preserved duplicate');
                    """;
                await command.ExecuteNonQueryAsync();
            }
            await new SqliteDatabase(connections, new SchemaMigrationRunner(clock, [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration(), new ContactActivityMigration(), new CalendarRemindersMigration(), new LibraryExtractionMigration()])).InitializeAsync();
            Assert.Single(Directory.GetFiles(directory, "*.backup"));
            var writes = new SqliteWriteQueue(connections);
            var reads = new MailReadRepository(writes, connections);
            var messages = new MessageRepository(writes, connections);
            var first = await reads.UpsertMessageAsync(1, "server:1", "Updated", null, null, 1, 2, 0, false, "none", null);
            var second = await reads.UpsertMessageAsync(1, "server:1", "Changed", null, null, 1, 2, 1, false, "none", null);
            Assert.Equal(1, first); Assert.Equal(first, second);
            Assert.Equal(2, (await messages.GetByFolderAsync(1)).Count);
            await reads.SaveBodyAsync(first, "bodyneedle", null, null, null);
            Assert.Single(await messages.SearchAsync("bodyneedle"));
            await reads.SaveBodyAsync(first, "replacementneedle", null, null, null);
            Assert.Empty(await messages.SearchAsync("bodyneedle"));
            Assert.Single(await messages.SearchAsync("replacementneedle"));
            await writes.ExecuteAsync(async (connection, transaction, ct) =>
            {
                await using var command = connection.CreateCommand(); command.Transaction = transaction;
                command.CommandText = "INSERT INTO attachments(message_id,filename,type_group,direction,received_utc) VALUES(1,'uniquefile.pdf','pdf','received',0)";
                await command.ExecuteNonQueryAsync(ct);
            });
            Assert.Single(await messages.SearchAsync("uniquefile"));
            Assert.Empty(await messages.SearchAsync("replacementneedle", accountId: 2));
            Assert.Equal(1, (await new MailFolderRepository(writes, connections).GetForAccountAsync(1)).Single().UnreadCount);
            await new AccountRepository(writes, connections, clock).DeleteAsync(1);
            Assert.Empty(await messages.SearchAsync("replacementneedle"));
            Assert.Empty(await messages.SearchAsync("uniquefile"));
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task StreamedBlobsDeduplicateEnforceLimitsAndMaintenanceWorks()
    {
        var directory = Path.Combine(Path.GetTempPath(), "waraka-blob-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try
        {
            var connections = new SqliteConnectionFactory(Path.Combine(directory, "mail.db")); var clock = new SystemAppClock();
            await new SqliteDatabase(connections, new SchemaMigrationRunner(clock, [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration(), new ContactActivityMigration(), new CalendarRemindersMigration(), new LibraryExtractionMigration()])).InitializeAsync();
            var writes = new SqliteWriteQueue(connections); var blobs = new AttachmentBlobRepository(writes, connections, 1024);
            var data = Enumerable.Range(0, 1000).Select(i => (byte)i).ToArray();
            var hash = await blobs.StoreAsync(new MemoryStream(data), data.Length);
            Assert.Equal(hash, await blobs.StoreAsync(new MemoryStream(data), data.Length));
            await blobs.ReleaseAsync(hash); Assert.Equal(data, await blobs.GetAsync(hash));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await blobs.StoreAsync(new MemoryStream(data), 1025));
            await Assert.ThrowsAsync<EndOfStreamException>(() => blobs.StoreAsync(new MemoryStream([1, 2]), 3));
            await using (var connection = await connections.OpenAsync())
            {
                await using var command = connection.CreateCommand(); command.CommandText = "SELECT count(*) FROM attachment_blobs WHERE content_hash LIKE 'pending:%'";
                Assert.Equal(0L, (long)(await command.ExecuteScalarAsync())!);
            }
            var maintenance = new App.Data.StorageMaintenance(writes, connections);
            Assert.True(await maintenance.CheckIntegrityAsync()); await maintenance.VacuumAsync(); Assert.True(await maintenance.CheckIntegrityAsync());
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task AccountDeletionRemovesQueuedWorkOwnedContactsAndLastBlobReference()
    {
        var directory = Path.Combine(Path.GetTempPath(), "waraka-delete-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try
        {
            var connections = new SqliteConnectionFactory(Path.Combine(directory, "mail.db")); var clock = new SystemAppClock();
            await new SqliteDatabase(connections, new SchemaMigrationRunner(clock, [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration(), new ContactActivityMigration(), new CalendarRemindersMigration(), new LibraryExtractionMigration()])).InitializeAsync();
            var writes = new SqliteWriteQueue(connections);
            await writes.ExecuteAsync(async (connection, transaction, ct) =>
            {
                await using var command = connection.CreateCommand(); command.Transaction = transaction;
                command.CommandText = """
                    INSERT INTO accounts VALUES(1,'Account','imap','example@example.test','{}','secret','{}',0);
                    INSERT INTO folders(id,account_id,server_path) VALUES(1,1,'INBOX');
                    INSERT INTO messages(id,folder_id) VALUES(1,1);
                    INSERT INTO contacts(id,account_id) VALUES(1,1);
                    INSERT INTO contact_emails(contact_id,addr) VALUES(1,'example@example.test');
                    INSERT INTO attachment_blobs VALUES('hash',X'010203',1);
                    INSERT INTO attachments(message_id,filename,type_group,direction,received_utc,content_hash) VALUES(1,'file','other','received',0,'hash');
                    INSERT INTO outbox(account_id,state) VALUES(1,'pending');
                    INSERT INTO pending_ops(account_id,kind,target,payload_json,created_utc,state) VALUES(1,'flag','server','{}',0,'pending');
                    """;
                await command.ExecuteNonQueryAsync(ct);
            });
            await new AccountRepository(writes, connections, clock).DeleteAsync(1);
            await using var connection = await connections.OpenAsync(); await using var query = connection.CreateCommand();
            query.CommandText = "SELECT (SELECT count(*) FROM outbox)+(SELECT count(*) FROM pending_ops)+(SELECT count(*) FROM contacts)+(SELECT count(*) FROM contact_emails)+(SELECT count(*) FROM attachment_blobs)";
            Assert.Equal(0L, (long)(await query.ExecuteScalarAsync())!);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }
}
