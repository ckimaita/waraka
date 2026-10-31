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
            var encrypted = mime.Body is MimeKit.Cryptography.ApplicationPkcs7Mime { SecureMimeType: MimeKit.Cryptography.SecureMimeType.EnvelopedData };
            var protection = WindowsSmimeService.Inspect(mime, cancellationToken);
            if (protection is App.Core.Security.SmimeState.CannotDecrypt or App.Core.Security.SmimeState.Unavailable or App.Core.Security.SmimeState.Invalid) throw new InvalidDataException("Outgoing protected content could not be recovered safely.");
            var attachments = new List<ComposeAttachment>();
            var remaining = 25 * 1024 * 1024;
            foreach (var entity in mime.Attachments)
            {
                if (attachments.Count == 20) throw new InvalidDataException("ComposeAttachmentsTooLarge");
                using var decoded = new Rendering.BoundedMemoryStream(remaining);
                if (entity is MimePart part && part.Content is not null) await part.Content.DecodeToAsync(decoded, cancellationToken);
                else if (entity is MessagePart { Message: { } nested }) await nested.WriteToAsync(decoded, cancellationToken);
                else throw new InvalidDataException("Unsupported recovery attachment.");
                remaining -= checked((int)decoded.Length);
                attachments.Add(new(AttachmentNames.Safe(entity.ContentDisposition?.FileName ?? entity.ContentType.Name ?? "attachment"), entity.ContentType.MimeType, decoded.ToArray()));
            }
            var draft = new ComposeDraft(original.AccountId, mime.To.ToString(), mime.Cc.ToString(), mime.Bcc.ToString(), mime.Subject ?? "", mime.TextBody ?? "", attachments, mime.InReplyTo, mime.References.TakeLast(100).ToArray(), new(protection is not (App.Core.Security.SmimeState.None or App.Core.Security.SmimeState.DecryptedUnsigned), encrypted));
            await drafts.RecoverOutgoingAsync(id, draft, original.RawMime!, cancellationToken);
        }
        catch
        {
            await outbox.ReleaseRecoveryAsync(id, CancellationToken.None); throw;
        }
    }, cancellationToken);
}
