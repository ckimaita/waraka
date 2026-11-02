using App.Core.Accounts;
using App.Core.Mail;
using App.Core.Providers;
using App.Data.Models;
using App.Data.Repositories;
using App.Mail.Rendering;
using NodaTime;

namespace App.Mail;

public sealed class ReadMailService(
    IMailProviderFactory providers, AccountRepository accounts, MailFolderRepository folders,
    MessageRepository messages, MailReadRepository bodies, MessageIdentityRepository identities,
    SafeMessageRenderer renderer, IActiveAccountScope activeAccount, AttachmentRepository? attachments = null) : IReadMailService
{
    public Task<MailMessage?> FindMessageAsync(string id, CancellationToken token = default) => Task.Run(async () =>
    {
        if (!long.TryParse(id, out var messageId) || await AccountAsync(token) is not { } account) return null;
        var result = await messages.FindForAccountAsync(account, messageId, token); return result is null ? null : Project(result);
    }, token);
    private async Task<long?> AccountAsync(CancellationToken token)
    {
        var available = await accounts.ListAsync(token);
        return available.FirstOrDefault(a => a.Id == activeAccount.AccountId)?.Id
            ?? available.FirstOrDefault(a => a.Kind == AccountKinds.Imap)?.Id;
    }

    public Task<IReadOnlyList<MailFolder>> LoadFoldersAsync(CancellationToken cancellationToken = default) => Task.Run<IReadOnlyList<MailFolder>>(async () =>
    {
        var account = await AccountAsync(cancellationToken);
        if (account is null) return [];
        return (await folders.GetForAccountAsync(account.Value, cancellationToken))
            .Select(f => new MailFolder(f.Id.ToString(), f.ServerPath, f.Role, true, f.UnreadCount)).ToArray();
    }, cancellationToken);

    public Task<IReadOnlyList<MailMessage>> LoadWindowAsync(MailWindowRequest request, CancellationToken cancellationToken = default) => Task.Run<IReadOnlyList<MailMessage>>(async () =>
    {
        if (!long.TryParse(request.FolderId, out var id)) return [];
        var account = await AccountAsync(cancellationToken);
        if (account is null || !(await folders.GetForAccountAsync(account.Value, cancellationToken)).Any(f => f.Id == id)) return [];
        var offset = 0;
        if (request.Cursor is not null && (!int.TryParse(request.Cursor, out offset) || offset < 0)) throw new ArgumentException();
        return (await messages.QueryFolderAsync(id, request.Query ?? new(), request.Limit, offset, cancellationToken)).Select(Project).ToArray();
    }, cancellationToken);

    public Task<MailMessageBody> LoadBodyAsync(string messageId, bool allowRemoteContent = false, CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        if (!long.TryParse(messageId, out var id)) throw new ProviderException(ProviderErrorKind.Local, "Invalid local message identity.");
        var identity = await identities.FindAsync(id, cancellationToken);
        if (identity is null || identity.AccountId != await AccountAsync(cancellationToken))
            throw new ProviderException(ProviderErrorKind.Local, "Message is unavailable in the active account.");
        var cached = await bodies.GetBodyAsync(id, cancellationToken);
        // A body row records a completed fetch even when an ordinary/attachment-only message has no text.
        // Keep unavailable S/MIME content retryable after certificates/platform support change.
        if (cached is not null && (cached.TextBody is not null || cached.HtmlBody is not null ||
            cached.Smime is not (App.Core.Security.SmimeState.CannotDecrypt or App.Core.Security.SmimeState.Unavailable)))
            return renderer.Render(new MessageContent(messageId, cached.TextBody, cached.HtmlBody, attachments is null ? [] : await attachments.GetForMessageAsync(identity.AccountId, id, cancellationToken), ReplyContext(cached.RawHeaders), cached.Smime), allowRemoteContent);
        if (identity.ServerId is null) throw new ProviderException(ProviderErrorKind.Local, "Message content is not cached.");
        var provider = await providers.CreateForAccountAsync(identity.AccountId, cancellationToken);
        await using var lifetime = provider as IAsyncDisposable;
        var content = await provider.FetchContentAsync(identity.ServerId, cancellationToken);
        var rendered = renderer.Render(content with { Id = messageId }, allowRemoteContent);
        await bodies.SaveBodyAsync(id, content.Text, content.Html, rendered.SanitizedHtml, System.Text.Json.JsonSerializer.Serialize(content.ReplyContext), cancellationToken, content.Smime, content.StructuredData, content.StructuredStatus, content.DocumentCulture);
        if (attachments is not null) await attachments.IndexAsync(id, content.Attachments, cancellationToken);
        return rendered;
    }, cancellationToken);

    public Task<IReadOnlyList<MailMessage>> SearchAsync(string query, int limit = 100, CancellationToken cancellationToken = default) => Task.Run<IReadOnlyList<MailMessage>>(async () =>
    {
        var account = await AccountAsync(cancellationToken);
        if (account is null || string.IsNullOrWhiteSpace(query)) return [];
        return (await messages.SearchAsync(query, limit, cancellationToken, account)).Select(Project).ToArray();
    }, cancellationToken);

    private static MailMessage Project(MessageListItem m) => new(m.Id.ToString(), m.FolderId.ToString(), null, m.Subject, m.FromAddress,
        m.DateUtc is { } date ? Instant.FromUnixTimeMilliseconds(date) : null, m.Size,
        new[] { (1, "Seen"), (2, "Flagged"), (4, "Answered"), (8, "Draft"), (16, "Deleted") }
            .Where(flag => (m.Flags & flag.Item1) != 0).Select(flag => flag.Item2).ToHashSet(StringComparer.OrdinalIgnoreCase),
        m.HasAttachments, m.Snippet, m.FromName, m.ReceivedUtc is { } received ? Instant.FromUnixTimeMilliseconds(received) : null, m.ProviderLabels);
    private static MailReplyContext? ReplyContext(string? value)
    {
        if (value is null || value.Length > 65536) return null;
        try
        {
            var context = System.Text.Json.JsonSerializer.Deserialize<MailReplyContext>(value);
            return context?.ReplyTo is not null && context.To is not null && context.Cc is not null ? context : null;
        }
        catch (System.Text.Json.JsonException)
        {
            // Older caches stored RFC headers rather than the current JSON metadata.
            // Recover only what is actually present, without a network fetch or guessed recipients.
            try
            {
                using var input = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(value));
                var headers = MimeKit.HeaderList.Load(input);
                static string[] Addresses(string? text) => text is not null && MimeKit.InternetAddressList.TryParse(text, out var list)
                    ? list.Mailboxes.Select(a => a.Address).Take(1000).ToArray() : [];
                var replyTo = Addresses(headers[MimeKit.HeaderId.ReplyTo]); var to = Addresses(headers[MimeKit.HeaderId.To]); var cc = Addresses(headers[MimeKit.HeaderId.Cc]);
                var id = headers[MimeKit.HeaderId.MessageId] is { } raw ? MimeKit.Utils.MimeUtils.ParseMessageId(raw) : null;
                return replyTo.Length + to.Length + cc.Length == 0 && id is null ? null : new(replyTo, to, cc, id, MimeKit.Utils.MimeUtils.EnumerateReferences(headers[MimeKit.HeaderId.References] ?? "").TakeLast(100).ToArray());
            }
            catch (FormatException) { return null; }
        }
    }
}
