using App.Core.Accounts;
using App.Core.Mail;
using App.Core.Providers;
using App.Core.Time;
using App.Data;
using App.Data.Repositories;
using App.Data.Sqlite;
using App.Mail;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;

namespace App.IntegrationTests;

public sealed class MailFeaturePersistenceTests : IAsyncLifetime
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "waraka-features-" + Guid.NewGuid().ToString("N"));
    private ServiceProvider services = null!; private long account, other, folder, message; private readonly ActiveAccountScope active = new();
    private T Get<T>() where T : notnull => services.GetRequiredService<T>();
    public async Task InitializeAsync()
    {
        var collection = new ServiceCollection(); collection.AddMailtreeData(Path.Combine(directory, "mail.db")); services = collection.BuildServiceProvider();
        await Get<SqliteDatabase>().InitializeAsync();
        account = await Get<AccountRepository>().AddAsync("Primary", "imap", "a@example.test", "{}", "reference", "{}");
        other = await Get<AccountRepository>().AddAsync("Other", "imap", "b@example.test", "{}", "reference2", "{}");
        active.Select(account);
        folder = await Get<MailFolderRepository>().UpsertAsync(account, "INBOX", "inbox", null, null, null, null);
        message = await Get<MailReadRepository>().UpsertMessageAsync(folder, "opaque:1", "secondary subject", "sender@example.test", null, 1000, 200, 0, false, "none", null);
    }
    public async Task DisposeAsync() { await services.DisposeAsync(); SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    [Fact]
    public async Task ReceiptDateSortingAndFiltersUseTheSameDateShownInTheList()
    {
        var reads = Get<MailReadRepository>(); var repository = Get<MessageRepository>();
        var deliveredLast = await reads.UpsertMessageAsync(folder, "delayed", "Delayed", null, null, 500, null, 0, false, "none", null, receivedUtc: 3000);
        await reads.UpsertMessageAsync(folder, "legacy", "Legacy", null, null, 2000, null, 0, false, "none", null);
        Assert.Equal(deliveredLast, (await repository.QueryFolderAsync(folder, new(), 10, 0))[0].Id);
        Assert.Equal(message, (await repository.QueryFolderAsync(folder, new(Sort: MailSort.DateOldest), 10, 0))[0].Id);
        Assert.Equal(deliveredLast, Assert.Single(await repository.QueryFolderAsync(folder, new(From: Instant.FromUnixTimeMilliseconds(2500)), 10, 0)).Id);
    }

    [Fact]
    public async Task MarkUnreadChangesCounterImmediatelyAndAttachmentIndexRepairsMarker()
    {
        var actions = new MailActionService(Get<SqliteWriteQueue>(), active, new SystemAppClock());
        Assert.Equal(1, Assert.Single(await Get<MailFolderRepository>().GetForAccountAsync(account)).UnreadCount);
        await actions.ApplyAsync([message.ToString()], MailAction.MarkRead);
        Assert.Equal(0, Assert.Single(await Get<MailFolderRepository>().GetForAccountAsync(account)).UnreadCount);
        await actions.ApplyAsync([message.ToString()], MailAction.MarkUnread);
        Assert.Equal(1, Assert.Single(await Get<MailFolderRepository>().GetForAccountAsync(account)).UnreadCount);
        await Get<AttachmentRepository>().IndexAsync(message, [new("part", "file.pdf", "application/pdf", 123)]);
        Assert.True(Assert.Single(await Get<MessageRepository>().GetByFolderAsync(folder)).HasAttachments);
        var page = await Get<AttachmentRepository>().QueryAsync(account, new(MessageId: message.ToString()));
        Assert.Equal("file.pdf", Assert.Single(page.Items).FileName);
        Assert.Empty((await Get<AttachmentRepository>().QueryAsync(other, new(MessageId: message.ToString()))).Items);
    }

    [Fact]
    public async Task SuggestionsAndSignaturesStayWithinTheirOwningAccount()
    {
        await Get<SqliteWriteQueue>().ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = "INSERT INTO contacts(id,account_id,display_name) VALUES(1,$account,'Contact'),(2,$other,'Other'),(3,NULL,'Unowned'); INSERT INTO contact_emails(contact_id,addr) VALUES(1,'contact@example.test'),(2,'other@example.test'),(3,'orphan@example.test')";
            command.Parameters.AddWithValue("$account", account); command.Parameters.AddWithValue("$other", other); await command.ExecuteNonQueryAsync(token);
        });
        var suggestions = Get<IRecipientSuggestions>();
        var result = await suggestions.FindAsync(account, "example");
        Assert.Contains(result, x => x.Address == "contact@example.test");
        Assert.Contains(result, x => x.Address == "sender@example.test");
        Assert.DoesNotContain(result, x => x.Address is "other@example.test" or "orphan@example.test");
        Assert.Empty(await suggestions.FindAsync(account, "' OR 1=1 --"));
        var preferences = Get<App.Core.Storage.IAppPreferences>();
        await preferences.SetSignatureAsync(account, "Primary signature"); await preferences.SetSignatureAsync(other, "Other signature");
        Assert.Equal("Primary signature", await preferences.GetSignatureAsync(account));
        await Get<AccountRepository>().DeleteAsync(account);
        Assert.Null(await preferences.GetSignatureAsync(account)); Assert.Equal("Other signature", await preferences.GetSignatureAsync(other));
    }

    [Fact]
    public async Task MailQueriesSortBeforePagingAndCombineFtsSenderDateAndAttachmentFilters()
    {
        var repository = Get<MessageRepository>();
        var second = await repository.AddAsync(folder, "Alpha", "z@example.test", null, 2000, 900, 1, true, "none", null);
        var third = await repository.AddAsync(folder, "Beta", "a@example.test", null, 3000, 800, 0, true, "none", null);
        var sorted = await repository.QueryFolderAsync(folder, new(Sort: MailSort.Size), 1, 0);
        Assert.Equal(second, Assert.Single(sorted).Id);
        Assert.Equal(third, Assert.Single(await repository.QueryFolderAsync(folder, new(Sort: MailSort.Size), 1, 1)).Id);
        Assert.Equal(third, (await repository.QueryFolderAsync(folder, new(Sort: MailSort.Size, UnreadFirst: true), 10, 0))[0].Id);
        var result = await repository.QueryFolderAsync(folder, new(Text: "Alpha", Sender: "Z@EXAMPLE", From: Instant.FromUnixTimeMilliseconds(2000), Before: Instant.FromUnixTimeMilliseconds(3000), HasAttachment: true), 10, 0);
        Assert.Equal(second, Assert.Single(result).Id);
        Assert.Empty(await repository.QueryFolderAsync(folder, new(Sender: "' OR 1=1 --"), 10, 0));
        Assert.Empty(await repository.QueryFolderAsync(folder, new(Before: Instant.FromUnixTimeMilliseconds(1000)), 10, 0));
        foreach (var (order, first) in new[] { (MailSort.Date, third), (MailSort.DateOldest, message), (MailSort.Sender, third), (MailSort.SenderDescending, second), (MailSort.Subject, second), (MailSort.SubjectDescending, message), (MailSort.Size, second), (MailSort.SizeSmallest, message) })
            Assert.Equal(first, Assert.Single(await repository.QueryFolderAsync(folder, new(Sort: order), 1, 0)).Id);
    }

    [Fact]
    public async Task SenderGroupTotalsSpanPagesRespectFiltersAndExcludeOtherAccounts()
    {
        var repository = Get<AttachmentRepository>();
        await repository.IndexAsync(message, Enumerable.Range(1, 105).Select(i => new AttachmentInfo(i.ToString(), "report-" + i + ".pdf", "application/pdf", 42)).ToArray());
        var nextMessage = await Get<MailReadRepository>().UpsertMessageAsync(folder, "opaque:case", "case", "SENDER@example.test", "Named Sender", 1000, 200, 0, true, "none", null);
        await repository.IndexAsync(nextMessage, [new("1", "extra.pdf", "application/pdf", 42), new("2", "photo.png", "image/png", 20)]);
        var otherFolder = await Get<MailFolderRepository>().UpsertAsync(other, "INBOX", "inbox", null, null, null, null);
        var foreign = await Get<MailReadRepository>().UpsertMessageAsync(otherFolder, "foreign", "foreign", "sender@example.test", null, 1000, 200, 0, true, "none", null);
        await repository.IndexAsync(foreign, [new("1", "foreign.pdf", "application/pdf", 42)]);
        var first = await repository.QueryAsync(account, new(Types: ["pdf"], BySender: true));
        var second = await repository.QueryAsync(account, new(Types: ["pdf"], BySender: true, Offset: 100));
        Assert.Equal(106, first.Total); Assert.Equal(100, first.Items.Count); Assert.Equal(6, second.Items.Count);
        Assert.All(first.Items.Concat(second.Items), row => { Assert.Equal(106, row.SenderMatchCount); Assert.Equal("sender@example.test", row.SenderGroupKey); });
        Assert.Single(first.Items.Concat(second.Items).Select(r => r.SenderGroupKey).Distinct());
        Assert.Contains(first.Items.Concat(second.Items), row => row.SenderDisplayName == "Named Sender");
        Assert.Null((await repository.QueryAsync(account, new(Limit: 1))).Items[0].SenderMatchCount);
    }

    [Fact]
    public async Task AttachmentOccurrencesAreIdempotentAndFilenameFiltersAreAccountScoped()
    {
        var repository = Get<AttachmentRepository>();
        await repository.IndexAsync(message, [new("1", "report.pdf", "application/pdf", 42), new("2", "photo.png", "image/png", 20)]);
        await repository.IndexAsync(message, [new("1", "report.pdf", "application/pdf", 42)]);
        Assert.Equal(2, (await repository.QueryAsync(account, new())).Total);
        var pdf = Assert.Single((await repository.QueryAsync(account, new(Search: "REPORT", Types: ["pdf"], MinimumBytes: 40))).Items);
        Assert.Equal(message.ToString(), pdf.MessageId); Assert.False(pdf.IsCached);
        Assert.Empty((await repository.QueryAsync(other, new())).Items);
        Assert.Empty((await repository.QueryAsync(account, new(Search: "secondary"))).Items);
        Assert.Empty((await repository.QueryAsync(account, new(Since: Instant.FromUnixTimeMilliseconds(1001)))).Items);
        Assert.Single(await Get<MessageRepository>().SearchAsync("report", accountId: account));
    }
    [Fact]
    public async Task AttachmentBlobReferencesReleaseWithMessageAndAccountDeletion()
    {
        var repository = Get<AttachmentRepository>(); var blobs = Get<AttachmentBlobRepository>();
        await repository.IndexAsync(message, [new("1", "one.txt", "text/plain", 3), new("2", "two.txt", "text/plain", 3)]);
        var rows = (await repository.QueryAsync(account, new())).Items;
        foreach (var row in rows)
        {
            var hash = await blobs.StoreAsync(new MemoryStream([1, 2, 3]), 3);
            Assert.True(await repository.AttachBlobAsync(account, row.Id, hash, 3, CancellationToken.None));
        }
        await using (var connection = await Get<SqliteConnectionFactory>().OpenAsync())
        {
            await using var command = connection.CreateCommand(); command.CommandText = "SELECT refcount FROM attachment_blobs"; Assert.Equal(2L, await command.ExecuteScalarAsync());
        }
        await Get<AccountRepository>().DeleteAsync(account);
        await using var final = await Get<SqliteConnectionFactory>().OpenAsync(); await using var count = final.CreateCommand(); count.CommandText = "SELECT count(*) FROM attachment_blobs"; Assert.Equal(0L, await count.ExecuteScalarAsync());
    }
    [Fact]
    public async Task FlagChangeAndServerIntentAreAtomicAndCrossAccountBatchRollsBack()
    {
        var actions = new MailActionService(Get<SqliteWriteQueue>(), active, new SystemAppClock());
        await actions.ApplyAsync([message.ToString()], MailAction.MarkRead);
        Assert.Equal(1, Assert.Single(await Get<MessageRepository>().GetByFolderAsync(folder)).Flags);
        var operation = Assert.Single(await Get<PendingOperationRepository>().GetPendingAsync()); Assert.Equal("opaque:1", operation.Target); Assert.Contains("Seen", operation.PayloadJson);
        await Get<MailReadRepository>().UpsertMessageAsync(folder, "opaque:1", "secondary subject", "sender@example.test", null, 1000, 200, 0, false, "none", null);
        Assert.Equal(1, Assert.Single(await Get<MessageRepository>().GetByFolderAsync(folder)).Flags);
        var otherFolder = await Get<MailFolderRepository>().UpsertAsync(other, "INBOX", "inbox", null, null, null, null);
        var otherMessage = await Get<MailReadRepository>().UpsertMessageAsync(otherFolder, "other:1", "other", null, null, null, null, 0, false, "none", null);
        await Assert.ThrowsAsync<ArgumentException>(() => actions.ApplyAsync([message.ToString(), otherMessage.ToString()], MailAction.Flag));
        Assert.Equal(1, Assert.Single(await Get<MessageRepository>().GetByFolderAsync(folder)).Flags);
        Assert.Single(await Get<PendingOperationRepository>().GetPendingAsync());
    }
    [Fact]
    public async Task MoveRequiresAccountOwnedDestinationAndDoesNotExpunge()
    {
        var actions = new MailActionService(Get<SqliteWriteQueue>(), active, new SystemAppClock());
        await Assert.ThrowsAsync<ArgumentException>(() => actions.ApplyAsync([message.ToString()], MailAction.Delete));
        var trash = await Get<MailFolderRepository>().UpsertAsync(account, "Trash", "trash", null, null, null, null);
        await actions.ApplyAsync([message.ToString()], MailAction.Delete);
        var operation = Assert.Single(await Get<PendingOperationRepository>().GetPendingAsync()); Assert.Equal("move", operation.Kind); Assert.Contains("Trash", operation.PayloadJson);
        Assert.Single(await Get<MessageRepository>().GetByFolderAsync(folder));
    }
    [Fact]
    public async Task FolderPoliciesDefaultToInheritanceAndRejectCrossAccountChanges()
    {
        var folders = Get<MailFolderRepository>(); var policy = Assert.Single(await folders.GetPoliciesAsync(account)); Assert.Equal("inherit", policy.Mode);
        await folders.SavePolicyAsync(account, policy with { Mode = "headers" });
        Assert.Equal("headers", Assert.Single(await folders.GetPoliciesAsync(account)).Mode);
        await Assert.ThrowsAsync<ArgumentException>(() => folders.SavePolicyAsync(other, policy with { Mode = "full" }));
        await Get<AccountRepository>().SavePolicyAsync(account, new(MirrorMode: "full"));
        Assert.Equal("full", AccountConfigSerializer.DeserializeSyncPolicy((await Get<AccountRepository>().GetByIdAsync(account))!.SyncPolicyJson)!.MirrorMode);
    }
    [Theory]
    [InlineData("../../evil.exe", "evil.exe")]
    [InlineData("..\\..\\evil.exe", "evil.exe")]
    [InlineData("CON.txt", "_CON.txt")]
    [InlineData("name\u202etxt.exe", "nametxt.exe")]
    [InlineData("..", "attachment")]
    public void AttachmentNamesCannotEscapeOrImpersonateFileTypes(string value, string expected) => Assert.Equal(expected, AttachmentNames.Safe(value));
    [Fact]
    public async Task FailedAccountBacklogCannotStarveAnotherAccountsOutgoingOrPendingWork()
    {
        await Get<SqliteWriteQueue>().ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = """
                WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<101)
                INSERT INTO pending_ops(account_id,kind,target,payload_json,created_utc,state) SELECT $account,'flag','first','{}',0,'pending' FROM n;
                WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<101)
                INSERT INTO outbox(account_id,raw_mime,state) SELECT $account,X'01','pending' FROM n;
                """;
            command.Parameters.AddWithValue("$account", account); await command.ExecuteNonQueryAsync(token);
        });
        await Get<PendingOperationRepository>().EnqueueAsync(other, "flag", "other", "{}");
        await Get<OutboxRepository>().EnqueueAsync(other, [2], 0);
        Assert.Equal(other, Assert.Single(await Get<PendingOperationRepository>().GetPendingAsync(accountId: other)).AccountId);
        Assert.Equal(other, Assert.Single(await Get<OutboxRepository>().GetPendingAsync(1, accountId: other)).AccountId);
    }
}
