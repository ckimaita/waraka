using App.Core.Time;
using App.Data.Migrations;
using App.Data.Repositories;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;

namespace App.Data.Tests;

public sealed class LocalStoreTests
{
    [Fact]
    public async Task AppearancePreferenceSurvivesReopeningAndRejectsUnknownValues()
    {
        await using var database = new TemporaryDatabase();
        var factory = new SqliteConnectionFactory(database.Path);
        await new SqliteDatabase(factory, new SchemaMigrationRunner(new SystemAppClock(), [new InitialSchemaMigration()])).InitializeAsync();
        var preferences = new App.Data.AppPreferences(factory, new SqliteWriteQueue(factory));
        Assert.Null(await preferences.GetThemeAsync());
        await preferences.SetThemeAsync("dark");
        var reopened = new App.Data.AppPreferences(factory, new SqliteWriteQueue(factory));
        Assert.Equal("dark", await reopened.GetThemeAsync());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reopened.SetThemeAsync("unknown"));
        Assert.Equal("dark", await reopened.GetThemeAsync());
        await reopened.SetThemeAsync("system"); Assert.Equal("system", await reopened.GetThemeAsync());
    }

    [Fact]
    public async Task InitialMigrationCreatesSchemaAndSupportsAccountRoundTrip()
    {
        await using var database = new TemporaryDatabase();
        var factory = new SqliteConnectionFactory(database.Path);
        var runner = new SchemaMigrationRunner(new SystemAppClock(), [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration(), new ContactActivityMigration(), new CalendarRemindersMigration(), new LibraryExtractionMigration()]);
        var store = new SqliteDatabase(factory, runner);

        await store.InitializeAsync();
        var writeQueue = new SqliteWriteQueue(factory);
        var accounts = new AccountRepository(writeQueue, factory, new SystemAppClock());
        var id = await accounts.AddAsync("Primary", "imap", "user@example.com", "{}", "secret-1", "{\"mode\":\"window\"}");
        var results = await accounts.ListAsync();

        var account = Assert.Single(results);
        Assert.Equal(id, account.Id);
        Assert.Equal("Primary", account.DisplayName);
        Assert.Equal("user@example.com", account.Email);

        await using var connection = await factory.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT journal_mode FROM pragma_journal_mode;";
        Assert.Equal("wal", (await command.ExecuteScalarAsync())?.ToString());
    }

    [Fact]
    public async Task MessageSearchUsesFts5AndOutboxPersistsDurableWork()
    {
        await using var database = new TemporaryDatabase();
        var factory = new SqliteConnectionFactory(database.Path);
        var runner = new SchemaMigrationRunner(new SystemAppClock(), [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration(), new ContactActivityMigration(), new CalendarRemindersMigration(), new LibraryExtractionMigration()]);
        await new SqliteDatabase(factory, runner).InitializeAsync();
        var writeQueue = new SqliteWriteQueue(factory);
        var accountRepository = new AccountRepository(writeQueue, factory, new SystemAppClock());
        var accountId = await accountRepository.AddAsync("Primary", "imap", "user@example.com", "{}", "secret-1", "{}");
        var folderId = await writeQueue.ExecuteAsync(async (connection, transaction, cancellationToken) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO folders(account_id, server_path) VALUES ($accountId, 'INBOX'); SELECT last_insert_rowid();";
            command.Parameters.AddWithValue("$accountId", accountId);
            return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken));
        });

        var messages = new MessageRepository(writeQueue, factory);
        await messages.AddAsync(folderId, "Project planning", "user@example.com", "User", 100, 50, 0, false, "partial", "Quarterly project planning");
        var searchResults = await messages.SearchAsync("planning");
        var outbox = new OutboxRepository(writeQueue, factory);
        var outboxId = await outbox.EnqueueAsync(accountId, [1, 2, 3], 100);
        var pending = await outbox.GetPendingAsync(100);

        Assert.Single(searchResults);
        Assert.Equal("Project planning", searchResults[0].Subject);
        Assert.Equal(outboxId, Assert.Single(pending).Id);
    }

    [Fact]
    public async Task PendingOperationsAndBlobReferencesAreDurable()
    {
        await using var database = new TemporaryDatabase();
        var factory = new SqliteConnectionFactory(database.Path);
        var runner = new SchemaMigrationRunner(new SystemAppClock(), [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration(), new ContactActivityMigration(), new CalendarRemindersMigration(), new LibraryExtractionMigration()]);
        await new SqliteDatabase(factory, runner).InitializeAsync();
        var writeQueue = new SqliteWriteQueue(factory);
        var pendingOperations = new PendingOperationRepository(writeQueue, factory, new SystemAppClock());
        var blobStore = new AttachmentBlobRepository(writeQueue, factory);

        var operationId = await pendingOperations.EnqueueAsync(null, "flag", "message:1", "{\"flag\":true}");
        await blobStore.PutAsync(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(new byte[] { 1, 2, 3 })), [1, 2, 3]);
        await blobStore.PutAsync(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(new byte[] { 1, 2, 3 })), [1, 2, 3]);
        await blobStore.ReleaseAsync(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(new byte[] { 1, 2, 3 })));
        var operations = await pendingOperations.GetPendingAsync();

        Assert.Equal(operationId, Assert.Single(operations).Id);
        Assert.Equal([1, 2, 3], await blobStore.GetAsync(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(new byte[] { 1, 2, 3 }))));

        await blobStore.ReleaseAsync(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(new byte[] { 1, 2, 3 })));
        Assert.Null(await blobStore.GetAsync(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(new byte[] { 1, 2, 3 }))));
    }

    [Fact]
    public async Task NewerSchemaVersionIsRejected()
    {
        await using var database = new TemporaryDatabase();
        var factory = new SqliteConnectionFactory(database.Path);
        await using (var connection = await factory.OpenAsync())
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE schema_migrations(version INTEGER PRIMARY KEY, applied_utc INTEGER NOT NULL); INSERT INTO schema_migrations VALUES (99, 0);";
            await command.ExecuteNonQueryAsync();
        }

        var runner = new SchemaMigrationRunner(new SystemAppClock(), [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration(), new ContactActivityMigration(), new CalendarRemindersMigration(), new LibraryExtractionMigration()]);
        await using var migratedConnection = await factory.OpenAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.MigrateAsync(migratedConnection));
    }

    private sealed class TemporaryDatabase : IAsyncDisposable
    {
        public TemporaryDatabase()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"waraka-tests-{Guid.NewGuid():N}.db");
        }

        public string Path { get; }

        public ValueTask DisposeAsync()
        {
            SqliteConnection.ClearAllPools();
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                var file = Path + suffix;
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }

            return ValueTask.CompletedTask;
        }
    }
}
