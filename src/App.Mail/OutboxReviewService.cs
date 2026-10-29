using App.Core.Mail;
using App.Data.Repositories;
using MimeKit;

namespace App.Mail;

public sealed class OutboxReviewService(OutboxRepository outbox, DraftRepository drafts) : IOutboxReviewService
{
    public Task<IReadOnlyList<OutboxReviewItem>> ListAsync(CancellationToken cancellationToken = default) => outbox.GetReviewAsync(cancellationToken);
    public Task RecoverAsDraftAsync(long id, CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        var original = await outbox.ReserveRecoveryAsync(id, cancellationToken) ?? throw new InvalidOperationException("Outgoing item is no longer available for review.");
        try
        {
            using var mime = await MimeMessage.LoadAsync(new MemoryStream(original.RawMime!), cancellationToken);
            var draft = new ComposeDraft(original.AccountId, mime.To.ToString(), mime.Cc.ToString(), mime.Bcc.ToString(), mime.Subject ?? "", mime.TextBody ?? "");
            await drafts.SaveAsync($"outbox-{id}", draft, original.RawMime!, cancellationToken);
            await outbox.SetStateAsync(id, "cancelled", null, cancellationToken);
        }
        catch
        {
            await outbox.SetStateAsync(id, "needs_review", "SendOutcomeUnknown", CancellationToken.None); throw;
        }
    }, cancellationToken);
}
