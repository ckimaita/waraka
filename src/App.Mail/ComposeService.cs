using System.Text;
using App.Core.Mail;
using App.Data.Repositories;

namespace App.Mail;

public sealed class ComposeService(OutboxRepository outboxRepository) : IComposeService
{
	public Task<long> SaveToOutboxAsync(ComposeDraft draft, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(draft);
		if (string.IsNullOrWhiteSpace(draft.To))
		{
			throw new ArgumentException("At least one recipient is required.", nameof(draft));
		}

		var content = string.Join("\n", [
			$"To: {draft.To}",
			$"Cc: {draft.Cc}",
			$"Bcc: {draft.Bcc}",
			$"Subject: {draft.Subject}",
			"",
			draft.Body]);
		return outboxRepository.EnqueueAsync(draft.AccountId, Encoding.UTF8.GetBytes(content), null, cancellationToken);
	}
}
