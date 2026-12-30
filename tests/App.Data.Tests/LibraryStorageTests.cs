using App.Core.Library;
using App.Core.Security;
using App.Core.Time;
using App.Data.Library;
using App.Data.Migrations;
using App.Data.Repositories;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;

namespace App.Data.Tests;

public sealed class LibraryStorageTests : IAsyncLifetime
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "waraka-library-" + Guid.NewGuid().ToString("N") + ".db");
    private SqliteConnectionFactory connections = null!;
    private ExtractionRepository repository = null!;
    private MailReadRepository mail = null!;
    public async Task InitializeAsync()
    {
        connections = new(path); var writes = new SqliteWriteQueue(connections);
        await new SqliteDatabase(connections, new SchemaMigrationRunner(new SystemAppClock(), [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration(), new ContactActivityMigration(), new CalendarRemindersMigration(), new LibraryExtractionMigration()])).InitializeAsync();
        var accountScope = new App.Core.Accounts.ActiveAccountScope(); accountScope.Select(1);
        repository = new(connections, writes, accountScope); mail = new(writes, connections);
        await Sql("INSERT INTO accounts(id,display_name,kind,email,config_json,secret_ref,sync_policy_json,created_utc) VALUES(1,'Synthetic','imap','synthetic@example.test','{}','ref','{}',0); INSERT INTO folders(id,account_id,server_path) VALUES(1,1,'INBOX'); INSERT INTO messages(id,folder_id,smime_state) VALUES(1,1,'None');");
        await repository.RegisterAsync("test", 1, default);
        await mail.SaveBodyAsync(1, "Verification code 123456", null, null, null);
    }
    private async Task Sql(string sql) { await using var c = await connections.OpenAsync(); await using var cmd = c.CreateCommand(); cmd.CommandText = sql; await cmd.ExecuteNonQueryAsync(); }
    private async Task<object?> Scalar(string sql) { await using var c = await connections.OpenAsync(); await using var cmd = c.CreateCommand(); cmd.CommandText = sql; return await cmd.ExecuteScalarAsync(); }
    private static ExtractionBatch Batch() => new([new(LibraryKind.Code, "code:1", new(Value: "123456"), .9, new("text", 18, 6), ExtractionSourceKind.Generic)], []);
    [Fact]
    public async Task LinkPagingDeduplicatesDestinationsAndAppliesSenderFiltersBeforeChoosingNewestSource()
    {
        await Sql("INSERT INTO messages(id,folder_id,from_addr,subject,received_utc) VALUES(2,1,'old@example.test','older occurrence',1000),(3,1,'new@example.test','newest occurrence',2000),(4,1,'other@example.test','other destination',3000);");
        var payload = LibraryJson.Write(new LibraryPayload(Title: "Order", Url: "https://shop.example.test/order", Domain: "shop.example.test"));
        var range = LibraryJson.Write(new ExtractionRange("html"));
        await Sql($"INSERT INTO extractions(message_id,extractor,stable_key,kind,group_key,base_payload,confidence,source_range,source_kind,source_revision) VALUES(2,'test','a',0,'url:shared','{payload}',0.9,'{range}',0,'r1'),(3,'test','b',0,'url:shared','{payload}',0.9,'{range}',0,'r2'),(4,'test','c',0,'url:other','{payload.Replace("shop.example.test/order", "shop.example.test/other", StringComparison.Ordinal)}',0.9,'{range}',0,'r3');");

        var first = await repository.QueryAsync(new(LibraryTab.Links, Limit: 1));
        var second = await repository.QueryAsync(new(LibraryTab.Links, Offset: 1, Limit: 1));
        var oldSender = await repository.QueryAsync(new(LibraryTab.Links, Sender: "old@example.test"));

        Assert.Equal(2, first.Total);
        Assert.Single(first.Items);
        Assert.Single(second.Items);
        Assert.NotEqual(first.Items[0].GroupKey, second.Items[0].GroupKey);
        Assert.Equal(1, oldSender.Total);
        Assert.Equal("old@example.test", oldSender.Items.Single().Source.Sender);
    }
    [Fact]
    public async Task CommitsAreIdempotentAndVersionChangesScheduleReruns()
    {
        var work = Assert.Single(await repository.PendingAsync(1, "test", 1, default));
        var snapshot = Assert.IsType<LibrarySnapshot>(await repository.SnapshotAsync(work, default));
        Assert.True(await repository.CommitAsync(snapshot, Batch(), "complete", default));
        Assert.True(await repository.CommitAsync(snapshot, Batch(), "complete", default));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM extractions"));
        Assert.Empty(await repository.PendingAsync(1, "test", 1, default));
        await repository.RegisterAsync("test", 2, default);
        Assert.Single(await repository.PendingAsync(1, "test", 2, default));
        Assert.False(await repository.CommitAsync(snapshot, Batch(), "complete", default));
    }
    [Fact]
    public async Task ChangedBodiesAndRemovedAccountsRejectLateResults()
    {
        var work = Assert.Single(await repository.PendingAsync(1, "test", 1, default));
        var snapshot = Assert.IsType<LibrarySnapshot>(await repository.SnapshotAsync(work, default));
        Assert.Null(await repository.SnapshotAsync(work with { AccountId = 2 }, default));
        await mail.SaveBodyAsync(1, "New body", null, null, null);
        Assert.False(await repository.CommitAsync(snapshot, Batch(), "complete", default));
        var next = Assert.Single(await repository.PendingAsync(1, "test", 1, default));
        Assert.NotEqual(work.Key, next.Key);
        var current = Assert.IsType<LibrarySnapshot>(await repository.SnapshotAsync(next, default));
        await Sql("DELETE FROM accounts WHERE id=1");
        Assert.False(await repository.CommitAsync(current, Batch(), "complete", default));
        Assert.Equal(0L, await Scalar("SELECT count(*) FROM extractions"));
    }
    [Fact]
    public async Task EvictionRemovesPayloadButRetainsDismissalUntilSourceDeletion()
    {
        var work = Assert.Single(await repository.PendingAsync(1, "test", 1, default));
        var snapshot = Assert.IsType<LibrarySnapshot>(await repository.SnapshotAsync(work, default));
        Assert.True(await repository.CommitAsync(snapshot, Batch(), "complete", default));
        await Sql("INSERT INTO library_states(account_id,kind,group_key,dismissed) SELECT 1,kind,group_key,1 FROM extractions; INSERT INTO library_state_sources SELECT account_id,kind,group_key,1 FROM library_states; DELETE FROM message_bodies WHERE message_id=1;");
        Assert.Equal(DBNull.Value, await Scalar("SELECT base_payload FROM extractions"));
        Assert.Equal(1L, await Scalar("SELECT dismissed FROM library_states"));
        Assert.Empty(await repository.PendingAsync(1, "test", 1, default));
        await Sql("DELETE FROM messages WHERE id=1");
        Assert.Equal(0L, await Scalar("SELECT count(*) FROM library_states"));
    }
    [Theory]
    [InlineData(SmimeState.None, null, true)]
    [InlineData(SmimeState.Valid, null, false)]
    [InlineData(SmimeState.Valid, "{\"WasEncrypted\":false}", true)]
    [InlineData(SmimeState.Valid, "{\"WasEncrypted\":true}", false)]
    [InlineData(SmimeState.DecryptedUnsigned, "{\"WasEncrypted\":false}", false)]
    public void ProtectedContentIsExcluded(SmimeState state, string? headers, bool eligible) => Assert.Equal(eligible, LibraryBodyPolicy.Classify("private", null, null, headers, state).Eligible);
    [Fact]
    public void DecimalSerializationRetainsExactLargeValues()
    {
        var payload = new LibraryPayload(Amount: 9007199254740993.01m, Currency: "USD");
        var json = LibraryJson.Write(payload);
        Assert.Contains("\"9007199254740993.01\"", json);
        Assert.Equal(payload, LibraryJson.Read<LibraryPayload>(json));
    }
    public Task DisposeAsync() { SqliteConnection.ClearAllPools(); File.Delete(path); return Task.CompletedTask; }
}

