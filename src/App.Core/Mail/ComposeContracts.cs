namespace App.Core.Mail;

public sealed record ComposeDraft(
    long? AccountId,
    string To,
    string Cc,
    string Bcc,
    string Subject,
    string Body,
    IReadOnlyList<ComposeAttachment>? Attachments = null,
    string? InReplyTo = null, IReadOnlyList<string>? References = null, App.Core.Security.SmimeOptions? Smime = null, int UndoSeconds = 5);

public sealed record ComposeAttachment(string FileName, string ContentType, byte[] Content);

public sealed record LocalComposeDraft(string Id, ComposeDraft Draft);

public interface IComposeService
{
    Task<bool> IsDraftLocalOnlyAsync(string id, CancellationToken token = default) => Task.FromResult(false);
    Task<string> SaveDraftAsync(string? id, ComposeDraft draft, CancellationToken cancellationToken = default);
    Task DiscardDraftAsync(string id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LocalComposeDraft>> ListDraftsAsync(long accountId, CancellationToken cancellationToken = default);
    Task<bool> UndoAsync(long id, CancellationToken cancellationToken = default) => Task.FromResult(false);
    Task<long> SaveToOutboxAsync(ComposeDraft draft, CancellationToken cancellationToken = default);
}
