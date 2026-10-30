using App.Core.Accounts;
using App.Core.Mail;
using App.Core.Time;
using App.Data.Repositories;
using MimeKit;
using NodaTime;

namespace App.Mail;

public sealed class ComposeService(OutboxRepository outbox, AccountRepository accounts, IAppClock clock, DraftRepository? drafts = null) : IComposeService
{
    public Task<long> SaveToOutboxAsync(ComposeDraft draft, CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        var raw = await BuildMimeAsync(draft, true, cancellationToken);
        return await outbox.EnqueueAsync(draft.AccountId, raw, clock.GetCurrentInstant().Plus(Duration.FromSeconds(5)).ToUnixTimeMilliseconds(), cancellationToken);
    }, cancellationToken);
    public Task<string> SaveDraftAsync(string? id, ComposeDraft draft, CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        if (drafts is null) throw new InvalidOperationException();
        id ??= Guid.NewGuid().ToString("N");
        var raw = await BuildMimeAsync(draft, false, cancellationToken);
        await drafts.SaveAsync(id, draft, raw, cancellationToken); return id;
    }, cancellationToken);
    public Task DiscardDraftAsync(string id, CancellationToken cancellationToken = default) => drafts?.DiscardAsync(id, cancellationToken) ?? throw new InvalidOperationException();
    public Task<IReadOnlyList<LocalComposeDraft>> ListDraftsAsync(long accountId, CancellationToken cancellationToken = default) => drafts?.ListAsync(accountId, cancellationToken) ?? throw new InvalidOperationException();
    private async Task<byte[]> BuildMimeAsync(ComposeDraft draft, bool sending, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.AccountId is not { } accountId) throw new ArgumentException("ComposeAccountRequired");
        var account = await accounts.GetByIdAsync(accountId, cancellationToken) ?? throw new ArgumentException("ComposeAccountRequired");
        var config = AccountConfigSerializer.DeserializeImapConfig(account.ConfigJson);
        if (sending && (account.Kind != AccountKinds.Imap || string.IsNullOrWhiteSpace(config?.SmtpHost))) throw new ArgumentException("SmtpConfigurationRequired");
        foreach (var header in new[] { draft.To, draft.Cc, draft.Bcc, draft.Subject })
            if (header.Contains('\r') || header.Contains('\n') || header.Contains('\0')) throw new ArgumentException("ComposeInvalidHeader");
        using var message = new MimeMessage();
        try
        {
            message.From.Add(MailboxAddress.Parse(account.Email));
            if (!sending)
            {
                if (!string.IsNullOrWhiteSpace(draft.To)) message.Headers.Add(HeaderId.To, draft.To);
                if (!string.IsNullOrWhiteSpace(draft.Cc)) message.Headers.Add(HeaderId.Cc, draft.Cc);
                if (!string.IsNullOrWhiteSpace(draft.Bcc)) message.Headers.Add(HeaderId.Bcc, draft.Bcc);
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(draft.To)) message.To.AddRange(InternetAddressList.Parse(draft.To));
                if (!string.IsNullOrWhiteSpace(draft.Cc)) message.Cc.AddRange(InternetAddressList.Parse(draft.Cc));
                if (!string.IsNullOrWhiteSpace(draft.Bcc)) message.Bcc.AddRange(InternetAddressList.Parse(draft.Bcc));
            }
        }
        catch (ParseException) { throw new ArgumentException("ComposeInvalidRecipient"); }
        if (sending && !message.To.Mailboxes.Any() && !message.Cc.Mailboxes.Any() && !message.Bcc.Mailboxes.Any()) throw new ArgumentException("ComposeRecipientRequired");
        message.Subject = draft.Subject;
        var builder = new BodyBuilder { TextBody = draft.Body };
        long attachmentBytes = 0;
        foreach (var attachment in draft.Attachments ?? [])
        {
            attachmentBytes += attachment.Content.LongLength;
            if (attachmentBytes > 25 * 1024 * 1024 || (draft.Attachments?.Count ?? 0) > 20) throw new ArgumentException("ComposeAttachmentsTooLarge");
            if (string.IsNullOrWhiteSpace(attachment.FileName) || attachment.FileName.Any(c => char.IsControl(c) || c is '/' or '\\')) throw new ArgumentException("ComposeAttachmentInvalid");
            if (!ContentType.TryParse(attachment.ContentType, out var type)) type = new ContentType("application", "octet-stream");
            builder.Attachments.Add(attachment.FileName, attachment.Content, type);
        }
        message.Body = builder.ToMessageBody();
        message.MessageId = MimeKit.Utils.MimeUtils.GenerateMessageId();
        message.Date = clock.GetCurrentInstant().ToDateTimeOffset();
        var options = FormatOptions.Default.Clone();
        // Bcc is required for durable envelope reconstruction and is removed before SMTP transmission.
        options.HiddenHeaders.Remove(HeaderId.Bcc);
        using var stream = new MemoryStream();
        await message.WriteToAsync(options, stream, cancellationToken);
        return stream.ToArray();
    }
    public Task<bool> UndoAsync(long id, CancellationToken token = default) => outbox.UndoAsync(id, token);
}
