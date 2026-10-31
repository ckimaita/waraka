using App.Core.Accounts;
using App.Core.Mail;
using App.UI.Compose;

namespace App.UI.HeadlessTests;

public sealed class ComposeEnhancementsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EncryptedReplyAndForwardKeepQuotedContentProtected(bool reply)
    {
        var service = new Composer(); var scope = new ActiveAccountScope(); scope.Select(1);
        var model = new ComposeViewModel(service, scope);
        model.SetReplyContext(new([], [], [], "parent@example.test", [], WasEncrypted: true), includeThreading: reply);
        model.Body = "quoted confidential content";
        await model.SaveDraftAsync();
        Assert.True(service.Saved!.Smime!.Encrypt);
        Assert.Equal(reply ? "parent@example.test" : null, service.Saved.InReplyTo);
    }

    [Fact]
    public async Task AttachmentCommandsPersistBytesWithoutDependingOnSourceFileAndKeepOriginatingAccount()
    {
        var service = new Composer(); var scope = new ActiveAccountScope(); scope.Select(1);
        var model = new ComposeViewModel(service, scope);
        model.Restore(new("draft", new(1, "recipient@example.test", "", "", "subject", "body")));
        scope.Select(2);
        using (var source = new MemoryStream([1, 2, 3])) await model.AddAttachmentAsync("report.txt", source);
        Assert.Equal(1, service.Saved?.AccountId);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(service.Saved!.Attachments!).Content);
        model.SelectedAttachment = Assert.Single(model.Attachments); await model.RemoveAttachmentAsync();
        Assert.Empty(service.Saved.Attachments!);
        model.SetReplyContext(new([], [], [], "parent@example.test", ["root@example.test"]));
        model.WarnMissingReplyMetadata(); await model.SaveDraftAsync();
        Assert.Equal("parent@example.test", service.Saved.InReplyTo);
        Assert.Equal(new[] { "root@example.test", "parent@example.test" }, service.Saved.References);
        var restored = new ComposeViewModel(service, scope);
        restored.Restore(new("saved", service.Saved)); await restored.SaveDraftAsync();
        Assert.Equal("parent@example.test", service.Saved.InReplyTo);
        Assert.NotEmpty(model.ReplyNotice);
    }

    private sealed class Composer : IComposeService
    {
        public ComposeDraft? Saved;
        public Task<string> SaveDraftAsync(string? id, ComposeDraft draft, CancellationToken cancellationToken = default) { Saved = draft; return Task.FromResult(id ?? "draft"); }
        public Task DiscardDraftAsync(string id, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<LocalComposeDraft>> ListDraftsAsync(long accountId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<LocalComposeDraft>>([]);
        public Task<long> SaveToOutboxAsync(ComposeDraft draft, CancellationToken cancellationToken = default) { Saved = draft; return Task.FromResult(1L); }
    }
}
