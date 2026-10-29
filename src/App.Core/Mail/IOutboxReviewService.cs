namespace App.Core.Mail;

public sealed record OutboxReviewItem(long Id, string AccountName);
public interface IOutboxReviewService
{
    Task<IReadOnlyList<OutboxReviewItem>> ListAsync(CancellationToken cancellationToken = default);
    Task RecoverAsDraftAsync(long id, CancellationToken cancellationToken = default);
}
