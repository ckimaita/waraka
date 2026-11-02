using App.Data;
using App.Data.Sqlite;
using App.Data.Repositories;
using App.Core.Mail;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace App.Data.Tests;

public sealed class AttachmentFolderScopeTests : IAsyncLifetime
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "waraka-attachment-scope-" + Guid.NewGuid().ToString("N") + ".db");
    private ServiceProvider services = null!;
    private T Get<T>() where T : notnull => services.GetRequiredService<T>();
    public async Task InitializeAsync()
    {
        var collection = new ServiceCollection(); collection.AddMailtreeData(path); services = collection.BuildServiceProvider(); await Get<SqliteDatabase>().InitializeAsync();
        await Get<SqliteWriteQueue>().ExecuteAsync(async (c, t, ct) =>
        {
            await using var cmd = c.CreateCommand(); cmd.Transaction = t; cmd.CommandText = """
                INSERT INTO accounts(id,display_name,kind,email,config_json,secret_ref,sync_policy_json,created_utc) VALUES(1,'One','imap','one@example.test','{}','one','{}',0),(2,'Two','imap','two@example.test','{}','two','{}',0);
                INSERT INTO folders(id,account_id,server_path,role) VALUES(1,1,'Boîte de réception','inbox'),(2,1,'Envoyés','sent'),(3,1,'Brouillons','drafts'),(4,1,'Indésirables','junk'),(5,1,'Corbeille','trash'),(6,1,'Archives','archive'),(7,1,'Sent receipts',NULL),(8,2,'INBOX','inbox');
                INSERT INTO messages(id,folder_id,subject,from_addr) SELECT id,id,'fixture','sender@example.test' FROM folders;
                INSERT INTO attachments(id,message_id,part_id,filename,type_group,direction,sender_addr,received_utc) SELECT id,id,'1','fixture.txt','other',CASE WHEN id=2 THEN 'sent' ELSE 'received' END,'sender@example.test',id FROM messages;
                INSERT INTO attachment_blobs(content_hash,data,refcount) VALUES('shared',X'01',0);
                UPDATE attachments SET content_hash='shared',blob_state='cached' WHERE id IN(1,2);
                """; await cmd.ExecuteNonQueryAsync(ct);
        });
    }
    [Fact]
    public async Task GlobalScopeExcludesCanonicalRolesAcrossCountsPagingAndGroupingButKeepsEligibleCopies()
    {
        var repository = Get<AttachmentRepository>(); var first = await repository.QueryAsync(1, new(Search: "fixture", BySender: true, Limit: 2)); var second = await repository.QueryAsync(1, new(Search: "fixture", BySender: true, Offset: 2, Limit: 2));
        Assert.Equal(3, first.Total); Assert.Equal(3, second.Total); Assert.Equal(new long[] { 1, 6, 7 }, first.Items.Concat(second.Items).Select(x => x.Id).Order().ToArray()); Assert.All(first.Items, row => Assert.Equal(3, row.SenderMatchCount));
        Assert.True(first.Items.Concat(second.Items).Single(x => x.Id == 1).IsCached); Assert.Single((await repository.QueryAsync(2, new())).Items);
        foreach (var id in new[] { 2, 3, 4, 5 }) Assert.Single((await repository.QueryAsync(1, new(MessageId: id.ToString()))).Items);
        Assert.Empty((await repository.QueryAsync(2, new(MessageId: "2"))).Items);
    }
    [Fact]
    public async Task CurrentFolderMovesAndRoleChangesRefreshMembershipWithoutDeletingFiles()
    {
        var repo = Get<AttachmentRepository>(); await Get<SqliteWriteQueue>().ExecuteAsync(async (c, t, ct) => { await using var cmd = c.CreateCommand(); cmd.Transaction = t; cmd.CommandText = "UPDATE messages SET folder_id=1 WHERE id=2; UPDATE messages SET folder_id=5 WHERE id=1; UPDATE folders SET role='junk' WHERE id=7"; await cmd.ExecuteNonQueryAsync(ct); });
        var page = await repo.QueryAsync(1, new()); Assert.Equal(new long[] { 2, 6 }, page.Items.Select(x => x.Id).Order().ToArray()); Assert.Equal("sent", page.Items.Single(x => x.Id == 2).Direction);
        Assert.Single((await repo.QueryAsync(1, new(MessageId: "1"))).Items);
        await using var connection = await Get<SqliteConnectionFactory>().OpenAsync(); await using var query = connection.CreateCommand(); query.CommandText = "SELECT count(*) FROM attachments"; Assert.Equal(8L, await query.ExecuteScalarAsync()); query.CommandText = "SELECT count(*) FROM attachment_blobs"; Assert.Equal(1L, await query.ExecuteScalarAsync());
    }
    public async Task DisposeAsync() { await services.DisposeAsync(); SqliteConnection.ClearAllPools(); foreach (var suffix in new[] { "", "-wal", "-shm" }) if (File.Exists(path + suffix)) File.Delete(path + suffix); }
}
