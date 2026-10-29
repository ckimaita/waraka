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

	private sealed class FakeComposeService : IComposeService
	{
		public List<ComposeDraft> Drafts { get; } = [];

		public Task<long> SaveToOutboxAsync(ComposeDraft draft, CancellationToken cancellationToken = default)
		{
			Drafts.Add(draft);
			return Task.FromResult(1L);
		}
	}
}
