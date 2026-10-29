namespace App.Core.Mail;

public sealed record ComposeDraft(
	long? AccountId,
	string To,
	string Cc,
	string Bcc,
	string Subject,
	string Body);

public interface IComposeService
{
	Task<long> SaveToOutboxAsync(ComposeDraft draft, CancellationToken cancellationToken = default);
}
