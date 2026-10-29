using App.Core.Accounts;
using App.Core.Mail;
using App.UI.Compose;

namespace App.UI.HeadlessTests;

public sealed class ComposeTests
{
    [Fact]
    public async Task SaveRequiresRecipient()
    {
        var service = new FakeComposeService();
        var viewModel = new ComposeViewModel(service, new ActiveAccountScope());

        await viewModel.SaveAsync();

        Assert.Equal("At least one recipient is required.", viewModel.Status);
        Assert.Empty(service.Drafts);
    }

    [Fact]
    public async Task SaveQueuesCurrentDraftForActiveAccount()
    {
        var service = new FakeComposeService();
        var accountScope = new ActiveAccountScope();
        accountScope.Select(42);
        var viewModel = new ComposeViewModel(service, accountScope)
        {
            To = "person@example.test",
            Subject = "Hello",
            Body = "Message"
        };

        await viewModel.SaveAsync();

        var draft = Assert.Single(service.Drafts);
        Assert.Equal(42, draft.AccountId);
        Assert.Equal("person@example.test", draft.To);
        Assert.Equal("Saved to outbox", viewModel.Status);
    }

    [Fact]
    public async Task FailedDraftSavePreventsWindowClose()
    {
        var service = new FakeComposeService { FailDraftSaves = true }; var scope = new ActiveAccountScope(); scope.Select(42);
        var model = new ComposeViewModel(service, scope) { Body = "unsaved work" };
        Assert.False(await model.PrepareCloseAsync()); Assert.False(model.CanClose);
    }

    [Fact]
    public async Task QueuePreventsDuplicateSendAndUndoRestoresDurableDraft()
    {
        var service = new FakeComposeService(); var scope = new ActiveAccountScope(); scope.Select(42);
        var model = new ComposeViewModel(service, scope) { To = "person@example.test", Body = "message" };
        await model.SaveAsync(); await model.SaveAsync();
        Assert.Single(service.Drafts); Assert.False(model.IsEditingEnabled);
        await model.UndoAsync(); Assert.True(model.IsEditingEnabled); Assert.Single(service.SavedDrafts);
    }

    private sealed class FakeComposeService : IComposeService
    {
        public List<ComposeDraft> Drafts { get; } = [];
        public bool FailDraftSaves;
        public List<ComposeDraft> SavedDrafts { get; } = [];
        public Task<bool> UndoAsync(long id, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<string> SaveDraftAsync(string? id, ComposeDraft draft, CancellationToken cancellationToken = default)
        {
            if (FailDraftSaves) return Task.FromException<string>(new InvalidOperationException());
            SavedDrafts.Add(draft); return Task.FromResult(id ?? "draft");
        }
        public Task DiscardDraftAsync(string id, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<LocalComposeDraft>> ListDraftsAsync(long accountId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<LocalComposeDraft>>([]);

        public Task<long> SaveToOutboxAsync(ComposeDraft draft, CancellationToken cancellationToken = default)
        {
            Drafts.Add(draft);
            return Task.FromResult(1L);
        }
    }
}
