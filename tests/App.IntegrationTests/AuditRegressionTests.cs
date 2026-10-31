using App.Core.Accounts;
using App.Core.Providers;
using App.Core.Time;
using App.Core.Mail;
using App.Data;
using App.Data.Repositories;
using App.Data.Sqlite;
using App.Mail;
using App.Mail.Imap;
using App.Mail.Rendering;
using App.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using NodaTime;

namespace App.IntegrationTests;

public sealed class AuditRegressionTests : IAsyncLifetime
{
    [Fact]
    public async Task ReaderProjectsSenderReceiptTimeAndFlagsAcrossQueriesAndPendingUnstar()
    {
        var folder = await Get<MailFolderRepository>().UpsertAsync(accountId, "INBOX", "inbox", null, null, null, null);
        var repo = Get<MailReadRepository>();
        var id = await repo.UpsertMessageAsync(folder, "flagged-id", "receipt fixture", "sender@example.test", "Sender Name", 1000, 10, 3, false, "none", null, receivedUtc: 2000);
        var active = new ActiveAccountScope(); active.Select(accountId);
        var reader = new ReadMailService(new Factory(new Provider()), Get<AccountRepository>(), Get<MailFolderRepository>(), Get<MessageRepository>(), repo, Get<MessageIdentityRepository>(), new SafeMessageRenderer(), active);
        var projected = Assert.Single(await reader.LoadWindowAsync(new(folder.ToString())));
        Assert.True(projected.IsFlagged); Assert.Contains("Seen", projected.Flags);
        Assert.Equal("Sender Name", projected.FromName); Assert.Equal(Instant.FromUnixTimeMilliseconds(1000), projected.Date);
        Assert.Equal(Instant.FromUnixTimeMilliseconds(2000), projected.Received);
        Assert.True((await reader.FindMessageAsync(id.ToString()))!.IsFlagged);
        Assert.Equal(projected.Received, Assert.Single(await reader.SearchAsync("receipt")).Received);
        await new MailActionService(Get<SqliteWriteQueue>(), active, clock).ApplyAsync([id.ToString()], MailAction.Unflag);
        // A stale server flag snapshot must not undo the pending local unstar or erase receipt time.
        await repo.UpsertMessageAsync(folder, "flagged-id", "receipt fixture", "sender@example.test", "Sender Name", 1000, 10, 3, false, "none", null);
        projected = (await reader.FindMessageAsync(id.ToString()))!;
        Assert.False(projected.IsFlagged); Assert.Contains("Seen", projected.Flags);
        Assert.Equal(Instant.FromUnixTimeMilliseconds(2000), projected.Received);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    [InlineData(60)]
    public async Task ConfiguredUndoWindowControlsDurableSendEligibility(int seconds)
    {
        var outbox = Get<OutboxRepository>(); var composer = new ComposeService(outbox, Get<AccountRepository>(), clock);
        var id = await composer.SaveToOutboxAsync(new(accountId, "to@example.test", "", "", "subject", "body", UndoSeconds: seconds));
        Assert.Empty(await outbox.GetPendingAsync(clock.GetCurrentInstant().Plus(Duration.FromSeconds(seconds)).ToUnixTimeMilliseconds() - 1));
        Assert.Equal(id, Assert.Single(await outbox.GetPendingAsync(clock.GetCurrentInstant().Plus(Duration.FromSeconds(seconds)).ToUnixTimeMilliseconds())).Id);
    }
    [Fact]
    public async Task CachedProtectedBodyRetainsTrustSnapshotAndAttachmentMetadataWithoutNetwork()
    {
        var folder = await Get<MailFolderRepository>().UpsertAsync(accountId, "Projects/Nested", null, null, null, null, null);
        var id = await Get<MailReadRepository>().UpsertMessageAsync(folder, "protected-id", "cached", "sender@example.test", null, null, 10, 0, true, "cached", null);
        await Get<MailReadRepository>().SaveBodyAsync(id, "cached body", null, null, null, smime: App.Core.Security.SmimeState.Untrusted);
        await Get<AttachmentRepository>().IndexAsync(id, [new("smime:0", "fixture.txt", "text/plain", 3)]);
        var provider = new Provider(); var active = new ActiveAccountScope(); active.Select(accountId);
        var reader = new ReadMailService(new Factory(provider), Get<AccountRepository>(), Get<MailFolderRepository>(), Get<MessageRepository>(), Get<MailReadRepository>(), Get<MessageIdentityRepository>(), new SafeMessageRenderer(), active, Get<AttachmentRepository>());
        var body = await reader.LoadBodyAsync(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(App.Core.Security.SmimeState.Untrusted, body.Smime);
        Assert.Equal("fixture.txt", Assert.Single(body.Attachments).FileName); Assert.Equal(0, provider.BodyFetches);
    }
    [Theory]
    [InlineData("parent@example.test\r\nX-Injected: value")]
    [InlineData("not a message id")]
    public async Task ReplyHeadersRejectInjectionBeforeQueueing(string parent)
    {
        var composer = new ComposeService(Get<OutboxRepository>(), Get<AccountRepository>(), clock);
        await Assert.ThrowsAsync<ArgumentException>(() => composer.SaveToOutboxAsync(new(accountId, "to@example.test", "", "", "subject", "body", InReplyTo: parent)));
        Assert.Empty(await Get<OutboxRepository>().GetPendingAsync(long.MaxValue));
    }
    [Fact]
    public async Task LegacyCachedRfcHeadersRecoverReplyMetadataWithoutNetworkAccess()
    {
        var folder = await Get<MailFolderRepository>().UpsertAsync(accountId, "Projects/Nested", null, null, null, null, null);
        var id = await Get<MailReadRepository>().UpsertMessageAsync(folder, "legacy-id", "cached", "sender@example.test", null, null, 10, 0, false, "cached", null);
        await Get<MailReadRepository>().SaveBodyAsync(id, "cached body", null, null, "Reply-To: replies@example.test\r\nTo: primary@example.test\r\nCc: copied@example.test\r\nMessage-ID: <old@example.test>\r\n\r\n");
        var provider = new Provider(); var active = new ActiveAccountScope(); active.Select(accountId);
        var reader = new ReadMailService(new Factory(provider), Get<AccountRepository>(), Get<MailFolderRepository>(), Get<MessageRepository>(), Get<MailReadRepository>(), Get<MessageIdentityRepository>(), new SafeMessageRenderer(), active);
        var body = await reader.LoadBodyAsync(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("replies@example.test", Assert.Single(body.ReplyContext!.ReplyTo));
        Assert.Equal("primary@example.test", Assert.Single(body.ReplyContext.To));
        Assert.Equal("copied@example.test", Assert.Single(body.ReplyContext.Cc));
        Assert.Equal("old@example.test", body.ReplyContext.MessageId); Assert.Equal(0, provider.BodyFetches);
        await Get<MailReadRepository>().SaveBodyAsync(id, "cached body", null, null, "{}");
        Assert.Null((await reader.LoadBodyAsync(id.ToString(System.Globalization.CultureInfo.InvariantCulture))).ReplyContext);
    }
    private readonly string directory = Path.Combine(Path.GetTempPath(), "waraka-audit-" + Guid.NewGuid().ToString("N"));
    private ServiceProvider services = null!;
    private long accountId;
    private readonly Clock clock = new();
    public async Task InitializeAsync()
    {
        var collection = new ServiceCollection(); collection.AddMailtreeData(Path.Combine(directory, "mail.db"));
        collection.AddSingleton<IAppClock>(clock); services = collection.BuildServiceProvider();
        await Get<SqliteDatabase>().InitializeAsync();
        var config = new ImapAccountConfig("imap.example.test", UserName: "sender@example.test", SmtpHost: "smtp.example.test");
        accountId = await Get<AccountRepository>().AddAsync("Account", "imap", "sender@example.test", AccountConfigSerializer.SerializeImapConfig(config), "secret", "{}");
    }
    public async Task DisposeAsync()
    {
        await services.DisposeAsync(); SqliteConnection.ClearAllPools(); Directory.Delete(directory, true);
    }
    private T Get<T>() where T : notnull => services.GetRequiredService<T>();

    [Fact]
    public async Task FolderHeadersOverrideIndexesOverFiveHundredOldMessagesWithoutFetchingBodies()
    {
        var provider = new Provider(); var path = "Projects/Nested";
        var folderId = await Get<MailFolderRepository>().UpsertAsync(accountId, path, "sent", null, null, null, null);
        var all = Enumerable.Range(1, 501).Select(i => new MessageHeader(ImapMessageIdentity.Create(path, 42, (uint)(502 - i)), null, "old sent", "sender@example.test", clock.Now.Minus(Duration.FromDays(200)), 100, new HashSet<string>())).ToArray();
        await Get<SyncStateRepository>().UpsertAsync(accountId, path, cursor: all[99].Id);
        await Get<MailFolderRepository>().SavePolicyAsync(accountId, new(folderId, path, "headers", 90));
        provider.Pages = new();
        for (var offset = 0; offset < all.Length; offset += 100) provider.Pages[offset == 0 ? "start" : all[offset - 1].Id] = all.Skip(offset).Take(100).ToArray();
        await Handler(new Factory(provider), new()).ExecuteAsync(new("account:headers", accountId, SyncJobKind.Account), CancellationToken.None);
        Assert.Equal(500, (await Get<MessageRepository>().GetByFolderAsync(folderId, 500)).Count);
        Assert.Single(await Get<MessageRepository>().GetByFolderAsync(folderId, 50, offset: 500));
        Assert.Equal(0, provider.BodyFetches);
    }

    [Fact]
    public async Task ComposeAttachmentBytesSurviveDraftReopenAndOutboxMime()
    {
        var composer = new ComposeService(Get<OutboxRepository>(), Get<AccountRepository>(), clock, Get<DraftRepository>());
        var draft = new ComposeDraft(accountId, "to@example.test", "", "", "attachment fixture", "body",
            [new("report.txt", "text/plain", [1, 2, 3])]);
        await composer.SaveDraftAsync("attachment-draft", draft);
        var restored = Assert.Single(await composer.ListDraftsAsync(accountId));
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(restored.Draft.Attachments!).Content);
        await composer.SaveToOutboxAsync(restored.Draft);
        var queued = Assert.Single(await Get<OutboxRepository>().GetPendingAsync(long.MaxValue));
        using var message = MimeMessage.Load(new MemoryStream(queued.RawMime!));
        var attachment = Assert.IsAssignableFrom<MimePart>(Assert.Single(message.Attachments));
        Assert.Equal("report.txt", attachment.FileName);
        using var decoded = new MemoryStream(); await attachment.Content!.DecodeToAsync(decoded);
        Assert.Equal(new byte[] { 1, 2, 3 }, decoded.ToArray());
        await Assert.ThrowsAsync<ArgumentException>(() => composer.SaveToOutboxAsync(draft with { Attachments = [new("../unsafe", "text/plain", [])] }));
        await Assert.ThrowsAsync<ArgumentException>(() => composer.SaveToOutboxAsync(draft with { Attachments = Enumerable.Range(0, 21).Select(i => new ComposeAttachment("file.txt", "text/plain", [])).ToArray() }));
    }

    [Fact]
    public async Task SyncPersistsNestedFolderIdentityAndIsIdempotentAndBodyFetchUsesStoredServerIdentity()
    {
        var provider = new Provider(); var factory = new Factory(provider); var progress = new SyncProgressStream();
        var handler = Handler(factory, progress);
        var job = new SyncJob("account:1", accountId, SyncJobKind.Account);
        await handler.ExecuteAsync(job, CancellationToken.None);
        await handler.ExecuteAsync(job, CancellationToken.None);
        var folder = Assert.Single(await Get<MailFolderRepository>().GetForAccountAsync(accountId));
        Assert.Equal("Projects/Nested", folder.ServerPath);
        var message = Assert.Single(await Get<MessageRepository>().GetByFolderAsync(folder.Id));
        Assert.Equal(1, provider.BodyFetches);
        var active = new ActiveAccountScope(); active.Select(accountId);
        var reader = new ReadMailService(factory, Get<AccountRepository>(), Get<MailFolderRepository>(), Get<MessageRepository>(), Get<MailReadRepository>(), Get<MessageIdentityRepository>(), new SafeMessageRenderer(), active);
        Assert.Equal("nested body", (await reader.LoadBodyAsync(message.Id.ToString())).PlainText);
        await Get<SqliteWriteQueue>().ExecuteAsync(async (connection, transaction, ct) =>
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = "DELETE FROM message_bodies"; await command.ExecuteNonQueryAsync(ct);
        });
        await reader.LoadBodyAsync(message.Id.ToString());
        Assert.Equal(provider.Identity, provider.LastBodyId);
        Assert.Equal(2, provider.BodyFetches);
        Assert.Empty(await Get<MessageRepository>().SearchAsync("nested", accountId: accountId + 1));
    }

    [Fact]
    public async Task DurableFailureHonorsRetryTimeAndClearsAfterSuccess()
    {
        var provider = new Provider { Fail = true }; var factory = new Factory(provider);
        var job = new SyncJob("account:failure", accountId, SyncJobKind.Account);
        var failures = new DurableJobState(Get<SqliteWriteQueue>(), Get<SqliteConnectionFactory>());
        await Handler(factory, new()).ExecuteAsync(job, CancellationToken.None);
        var failed = await failures.ReadAsync(job.Key, CancellationToken.None);
        Assert.Equal(1, failed.Attempts); Assert.True(failed.RetryAt > clock.GetCurrentInstant().ToUnixTimeMilliseconds());
        provider.Fail = false;
        await Handler(factory, new()).ExecuteAsync(job, CancellationToken.None);
        Assert.Empty(await Get<MailFolderRepository>().GetForAccountAsync(accountId));
        clock.Now = Instant.FromUnixTimeMilliseconds(failed.RetryAt + 1);
        await Handler(factory, new()).ExecuteAsync(job, CancellationToken.None);
        Assert.Single(await Get<MailFolderRepository>().GetForAccountAsync(accountId));
        Assert.Equal(0, (await failures.ReadAsync(job.Key, CancellationToken.None)).Attempts);
    }

    [Fact]
    public async Task ComposeCreatesUtf8MimeRejectsInjectionAndSupportsUndoBeforeClaim()
    {
        var outbox = Get<OutboxRepository>(); var compose = new ComposeService(outbox, Get<AccountRepository>(), clock);
        var draft = new ComposeDraft(accountId, "to@example.test", "", "hidden@example.test", "日本語 subject", "body");
        var id = await compose.SaveToOutboxAsync(draft);
        Assert.Empty(await outbox.GetPendingAsync(clock.GetCurrentInstant().ToUnixTimeMilliseconds()));
        var queued = Assert.Single(await outbox.GetPendingAsync(clock.GetCurrentInstant().Plus(Duration.FromSeconds(6)).ToUnixTimeMilliseconds()));
        using var mime = MimeMessage.Load(new MemoryStream(queued.RawMime!));
        Assert.Equal(draft.Subject, mime.Subject); Assert.Equal("hidden@example.test", Assert.Single(mime.Bcc.Mailboxes).Address);
        Assert.Equal("sender@example.test", Assert.Single(mime.From.Mailboxes).Address);
        await Assert.ThrowsAsync<ArgumentException>(() => compose.SaveToOutboxAsync(draft with { Subject = "subject\r\nBcc: attacker@example.test" }));
        await Assert.ThrowsAsync<ArgumentException>(() => compose.SaveToOutboxAsync(draft with { AccountId = null }));
        Assert.True(await compose.UndoAsync(id)); Assert.False(await outbox.ClaimAsync(id, clock.GetCurrentInstant().Plus(Duration.FromSeconds(6)).ToUnixTimeMilliseconds()));
        var second = await compose.SaveToOutboxAsync(draft);
        Assert.True(await outbox.ClaimAsync(second, clock.GetCurrentInstant().Plus(Duration.FromSeconds(6)).ToUnixTimeMilliseconds())); Assert.False(await compose.UndoAsync(second));
    }

    [Fact]
    public async Task OutboxRetriesDefinitePreSendFailureButNeverAutomaticallyRepeatsUncertainDelivery()
    {
        var composer = new ComposeService(Get<OutboxRepository>(), Get<AccountRepository>(), clock);
        await composer.SaveToOutboxAsync(new(accountId, "to@example.test", "", "", "subject", "body"));
        clock.Now = clock.Now.Plus(Duration.FromSeconds(6));
        var provider = new Provider { SendFailure = new ProviderException(ProviderErrorKind.Network, "not transmitted") };
        var factory = new Factory(provider); var job = new SyncJob("outbox:test", accountId, SyncJobKind.Outbox);
        await Handler(factory, new()).ExecuteAsync(job, CancellationToken.None);
        Assert.Single(await Get<OutboxRepository>().GetPendingAsync(clock.GetCurrentInstant().ToUnixTimeMilliseconds()));
        clock.Now = clock.Now.Plus(Duration.FromMinutes(10));
        provider.SendFailure = new ProviderException(ProviderErrorKind.DeliveryUncertain, "unknown outcome");
        await Handler(factory, new()).ExecuteAsync(job, CancellationToken.None);
        Assert.Empty(await Get<OutboxRepository>().GetPendingAsync(clock.GetCurrentInstant().ToUnixTimeMilliseconds()));
        await Handler(factory, new()).ExecuteAsync(job, CancellationToken.None);
        Assert.Equal(2, provider.SendCalls);
        await using var connection = await Get<SqliteConnectionFactory>().OpenAsync(); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT state FROM outbox"; Assert.Equal("needs_review", await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task DelegatingProviderDisposesInstancesOnSuccessAndFailure()
    {
        var provider = new Provider(); var wrapper = new AccountScopedMailProvider(new Factory(provider));
        await wrapper.ListFoldersAsync(); Assert.Equal(1, provider.Disposals);
        provider.Fail = true; await Assert.ThrowsAsync<ProviderException>(() => wrapper.ListFoldersAsync()); Assert.Equal(2, provider.Disposals);
    }

    [Fact]
    public async Task RecoveryRollsBackDraftWhenCancellationFailsAndPreservesExistingEdits()
    {
        var outbox = Get<OutboxRepository>(); var drafts = Get<DraftRepository>();
        var composer = new ComposeService(outbox, Get<AccountRepository>(), clock, drafts);
        var id = await composer.SaveToOutboxAsync(new(accountId, "to@example.test", "", "", "subject", "original"));
        Assert.True(await outbox.ClaimAsync(id, long.MaxValue)); await outbox.RecoverInterruptedAsync();
        await Get<SqliteWriteQueue>().ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = "CREATE TRIGGER fixture_recovery_abort BEFORE UPDATE OF state ON outbox WHEN NEW.state='cancelled' BEGIN SELECT RAISE(ABORT,'fixture rollback'); END";
            await command.ExecuteNonQueryAsync(token);
        });
        var review = new OutboxReviewService(outbox, drafts);
        await Assert.ThrowsAsync<SqliteException>(() => review.RecoverAsDraftAsync(id));
        Assert.Empty(await drafts.ListAsync(accountId)); Assert.Single(await review.ListAsync());
        await Get<SqliteWriteQueue>().ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = "DROP TRIGGER fixture_recovery_abort"; await command.ExecuteNonQueryAsync(token);
        });
        await composer.SaveDraftAsync("outbox-" + id, new(accountId, "to@example.test", "", "", "edited", "preserve my edits"));
        await review.RecoverAsDraftAsync(id);
        Assert.Equal("preserve my edits", Assert.Single(await drafts.ListAsync(accountId)).Draft.Body);
        Assert.Empty(await review.ListAsync());
    }

    [Fact]
    public async Task InterruptedOutgoingMessageCanBeRecoveredAsDraftWithoutReSending()
    {
        var outbox = Get<OutboxRepository>(); var composer = new ComposeService(outbox, Get<AccountRepository>(), clock);
        var id = await composer.SaveToOutboxAsync(new(accountId, "to@example.test", "", "hidden@example.test", "recover subject", "recover body", [new("fixture.txt", "text/plain", [1, 2, 3])], "parent@example.test", ["root@example.test", "parent@example.test"]));
        Assert.True(await outbox.ClaimAsync(id, clock.GetCurrentInstant().Plus(Duration.FromSeconds(6)).ToUnixTimeMilliseconds()));
        await outbox.RecoverInterruptedAsync();
        var review = new OutboxReviewService(outbox, Get<DraftRepository>());
        Assert.Single(await review.ListAsync()); await review.RecoverAsDraftAsync(id);
        Assert.Empty(await review.ListAsync()); Assert.Empty(await outbox.GetPendingAsync(long.MaxValue));
        var draft = Assert.Single(await Get<DraftRepository>().ListAsync(accountId));
        Assert.Equal("recover subject", draft.Draft.Subject); Assert.Equal("recover body", draft.Draft.Body.TrimEnd('\r', '\n'));
        Assert.Equal("outbox-" + id, draft.Id);
        Assert.Equal("hidden@example.test", draft.Draft.Bcc);
        Assert.Equal("parent@example.test", draft.Draft.InReplyTo);
        Assert.Equal(new[] { "root@example.test", "parent@example.test" }, draft.Draft.References);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(draft.Draft.Attachments!).Content);
        var recoveredComposer = new ComposeService(outbox, Get<AccountRepository>(), clock, Get<DraftRepository>());
        await recoveredComposer.SaveDraftAsync(draft.Id, draft.Draft);
        var persisted = Assert.Single(await Get<DraftRepository>().PendingAsync(accountId, CancellationToken.None));
        using var mime = MimeMessage.Load(new MemoryStream(persisted.RawMime));
        Assert.Equal("parent@example.test", mime.InReplyTo); Assert.Equal(2, mime.References.Count);
        using var decoded = new MemoryStream(); ((MimePart)Assert.Single(mime.Attachments)).Content!.DecodeTo(decoded);
        Assert.Equal(new byte[] { 1, 2, 3 }, decoded.ToArray());
    }

    [Fact]
    public async Task OldDatedImportDoesNotHideNewerMailOnLaterUidPages()
    {
        var provider = new Provider();
        var first = Enumerable.Range(0, 100).Select(i => new MessageHeader(ImapMessageIdentity.Create("Projects/Nested", 42, (uint)(1000 - i)), null, "page one", "sender@example.test", i == 0 ? clock.Now.Minus(Duration.FromDays(120)) : clock.Now, 100, new HashSet<string>())).ToArray();
        var last = new MessageHeader(ImapMessageIdentity.Create("Projects/Nested", 42, 1), null, "late page", "sender@example.test", clock.Now, 100, new HashSet<string>(), FromName: "Fixture Sender");
        provider.Pages = new() { ["start"] = first, [first[^1].Id] = [last] };
        await Handler(new Factory(provider), new()).ExecuteAsync(new("account:paging", accountId, SyncJobKind.Account), CancellationToken.None);
        var folder = Assert.Single(await Get<MailFolderRepository>().GetForAccountAsync(accountId));
        var stored = await Get<MessageRepository>().GetByFolderAsync(folder.Id, 500);
        Assert.Equal(100, stored.Count); Assert.Contains(stored, m => m.Subject == "late page");
        Assert.Equal("Fixture Sender", stored.Single(m => m.Subject == "late page").FromName);
    }

    [Fact]
    public async Task DraftsPersistIncompleteRecipientsAndTrackRevisionsUntilServerConfirmation()
    {
        var drafts = Get<DraftRepository>(); var composer = new ComposeService(Get<OutboxRepository>(), Get<AccountRepository>(), clock, drafts);
        var draft = new ComposeDraft(accountId, "incomplete-address", "", "", "draft subject", "text");
        var id = await composer.SaveDraftAsync(null, draft);
        Assert.Equal(draft, Assert.Single(await composer.ListDraftsAsync(accountId)).Draft);
        var revision = Assert.Single(await drafts.PendingAsync(accountId, CancellationToken.None));
        await composer.SaveDraftAsync(id, draft);
        Assert.Equal(revision.Revision, Assert.Single(await drafts.PendingAsync(accountId, CancellationToken.None)).Revision);
        await composer.SaveDraftAsync(id, draft with { Body = "edited body" });
        await drafts.MarkSyncedAsync(revision, "server-revision-1", CancellationToken.None);
        var edited = Assert.Single(await drafts.PendingAsync(accountId, CancellationToken.None));
        Assert.Equal("dirty", edited.State); Assert.Equal("server-revision-1", edited.ServerId);
        await drafts.MarkSyncedAsync(edited, "server-revision-2", CancellationToken.None);
        Assert.Empty(await drafts.PendingAsync(accountId, CancellationToken.None));
        await composer.DiscardDraftAsync(id);
        Assert.Empty(await composer.ListDraftsAsync(accountId));
        Assert.Equal("deleting", Assert.Single(await drafts.PendingAsync(accountId, CancellationToken.None)).State);
        await drafts.DeleteAsync(id); Assert.Empty(await drafts.PendingAsync(accountId, CancellationToken.None));
    }

    private DefaultSyncJobHandler Handler(Factory factory, SyncProgressStream progress) => new(factory, Get<AccountRepository>(), Get<MailFolderRepository>(), Get<MailReadRepository>(), Get<SyncStateRepository>(), Get<PendingOperationRepository>(), Get<OutboxRepository>(), new DurableJobState(Get<SqliteWriteQueue>(), Get<SqliteConnectionFactory>()), new RetryPolicy(random: new Random(1)), new ProviderErrorClassifier(), progress, clock);
    private sealed class Clock : IAppClock { public Instant Now = Instant.FromUtc(2026, 10, 29, 12, 0); public Instant GetCurrentInstant() => Now; }
    private sealed class Factory(Provider provider) : IMailProviderFactory
    {
        public Task<IMailProvider> CreateForAccountAsync(long id, CancellationToken cancellationToken = default) => Task.FromResult<IMailProvider>(provider);
        public Task<IMailProvider> GetDefaultProviderAsync(CancellationToken cancellationToken = default) => Task.FromResult<IMailProvider>(provider);
    }
    private sealed class Provider : IMailProvider, IAsyncDisposable
    {
        public Dictionary<string, IReadOnlyList<MessageHeader>>? Pages;
        public string Identity = ImapMessageIdentity.Create("Projects/Nested", 42, 17);
        public int Disposals; public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
        public bool Fail; public int BodyFetches; public string? LastBodyId; public Exception? SendFailure; public int SendCalls;
        public ProviderCapabilities Capabilities => new(ProviderCapability.None);
        public Task TestConnectionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<FolderInfo>> ListFoldersAsync(CancellationToken cancellationToken = default) => Fail
            ? Task.FromException<IReadOnlyList<FolderInfo>>(new ProviderException(ProviderErrorKind.Network, "offline"))
            : Task.FromResult<IReadOnlyList<FolderInfo>>([new("Projects/Nested", "Nested", null, true)]);
        public Task<IReadOnlyList<MessageHeader>> FetchHeadersAsync(string folderId, int limit, string? cursor = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MessageHeader>>(Pages is not null ? Pages.GetValueOrDefault(cursor ?? "start", []) : [new(Identity, null, "nested subject", "sender@example.test", Instant.FromUtc(2026, 10, 29, 10, 0), 100, new HashSet<string>())]);
        public Task<MessageContent> FetchContentAsync(string messageId, CancellationToken cancellationToken = default)
        { BodyFetches++; LastBodyId = messageId; return Task.FromResult(new MessageContent(messageId, "nested body", null, [])); }
        public Task SetFlagsAsync(string id, IReadOnlySet<string> flags, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task MoveAsync(string id, string destination, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task AppendAsync(string id, ReadOnlyMemory<byte> raw, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SendAsync(ReadOnlyMemory<byte> raw, CancellationToken cancellationToken = default) { SendCalls++; return SendFailure is null ? Task.CompletedTask : Task.FromException(SendFailure); }
    }
}
