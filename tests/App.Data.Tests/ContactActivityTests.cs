using App.Core.Accounts;
using App.Core.Contacts;
using App.Core.Mail;
using App.Core.Providers;
using App.Data;
using App.Data.Repositories;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
namespace App.Data.Tests;

public sealed class ContactActivityTests : IAsyncLifetime
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "waraka-contact-activity-" + Guid.NewGuid().ToString("N") + ".db");
    private ServiceProvider services = null!; private readonly ActiveAccountScope scope = new();
    private T Get<T>() where T : notnull => services.GetRequiredService<T>();
    public async Task InitializeAsync()
    {
        var services = new ServiceCollection(); services.AddSingleton<IActiveAccountScope>(scope); services.AddMailtreeData(path); this.services = services.BuildServiceProvider(); await Get<SqliteDatabase>().InitializeAsync();
        await Get<SqliteWriteQueue>().ExecuteAsync(async (c, t, ct) => { await using var cmd = c.CreateCommand(); cmd.Transaction = t; cmd.CommandText = "INSERT INTO accounts(id,display_name,kind,email,config_json,secret_ref,sync_policy_json,created_utc) VALUES(1,'One','imap','one@example.test','{}','one','{}',0),(2,'Two','imap','two@example.test','{}','two','{}',0); INSERT INTO folders(id,account_id,server_path,role) VALUES(1,1,'INBOX','inbox'),(2,1,'Sent','sent'),(3,1,'Junk','junk'),(4,2,'INBOX','inbox');"; await cmd.ExecuteNonQueryAsync(ct); }); scope.Select(1);
    }
    [Fact]
    public async Task MatchesAllContactAddressesWithoutCrossAccountOrSpecialFolderLeakage()
    {
        var people = Get<ILocalContactStore>(); var person = await people.SaveAsync(new(0, "Friend", ["friend@example.test", "ÉLISE@example.test"], [], "")); var other = await people.SaveAsync(new(0, "Same name", ["different@example.test"], [], ""));
        var mail = Get<MailReadRepository>();
        var incoming = await mail.UpsertMessageAsync(1, "1", "Received", "FRIEND@example.test", null, 1, null, 0, true, "none", null);
        var sent = await mail.UpsertMessageAsync(2, "2", "Sent", "one@example.test", null, 2, null, 0, true, "none", null, to: ["friend@example.test"]);
        var cc = await mail.UpsertMessageAsync(1, "3", "Cc", "another@example.test", null, 3, null, 0, false, "none", null, cc: ["élise@example.test"]);
        await mail.UpsertMessageAsync(3, "4", "Junk", "friend@example.test", null, 4, null, 0, false, "none", null);
        var privateMail = await mail.UpsertMessageAsync(4, "5", "Private", "friend@example.test", null, 5, null, 0, false, "none", null);
        await Get<AttachmentRepository>().IndexAsync(incoming, [new("1", "received.pdf", "application/pdf", 3)]); await Get<AttachmentRepository>().IndexAsync(sent, [new("1", "sent.pdf", "application/pdf", 3)]); await Get<AttachmentRepository>().IndexAsync(privateMail, [new("1", "private.pdf", "application/pdf", 3)]);
        var activity = await Get<IContactActivityService>().LoadAsync(person); Assert.Equal(3, activity.Messages.Count); Assert.Equal(cc.ToString(System.Globalization.CultureInfo.InvariantCulture), activity.Messages[0].Id); Assert.Single(activity.Files); Assert.Equal(1, activity.FileCount);
        Assert.Empty((await Get<IContactActivityService>().LoadAsync(other)).Messages);
        Assert.Single((await Get<AttachmentRepository>().QueryAsync(1, new(ContactId: person))).Items);
        scope.Select(2); Assert.Single((await Get<IContactActivityService>().LoadAsync(person)).Messages); scope.Select(null); Assert.Empty((await Get<IContactActivityService>().LoadAsync(person)).Messages);
        await people.DeleteAsync(person); Assert.Empty((await Get<AttachmentRepository>().QueryAsync(1, new(ContactId: person))).Items);
    }
    [Fact]
    public async Task CachedRecipientsAreIdempotentAndRefreshCanRemoveOldRecipientLinks()
    {
        var person = await Get<ILocalContactStore>().SaveAsync(new(0, "Friend", ["friend@example.test"], [], "")); var mail = Get<MailReadRepository>(); var id = await mail.UpsertMessageAsync(2, "1", "Sent", "one@example.test", null, 1, null, 0, false, "none", null);
        var context = new MailReplyContext([], ["friend@example.test"], [], null); var json = System.Text.Json.JsonSerializer.Serialize(context);
        await mail.SaveBodyAsync(id, "local", null, null, json); await mail.SaveBodyAsync(id, "local", null, null, json); Assert.Single((await Get<IContactActivityService>().LoadAsync(person)).Messages);
        await mail.UpsertMessageAsync(2, "1", "Sent", "one@example.test", null, 1, null, 0, false, "none", null, to: [], cc: []); Assert.Empty((await Get<IContactActivityService>().LoadAsync(person)).Messages);
    }
    public async Task DisposeAsync() { await services.DisposeAsync(); SqliteConnection.ClearAllPools(); foreach (var suffix in new[] { "", "-wal", "-shm" }) if (File.Exists(path + suffix)) File.Delete(path + suffix); }
}
