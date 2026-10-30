using App.Core.Accounts;
using App.Core.Mail;
using App.UI.Compose;

namespace App.UI.HeadlessTests;

public sealed class ComposeEnhancementsTests
{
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
        model.WarnMissingReplyMetadata(); await model.SaveDraftAsync();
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
