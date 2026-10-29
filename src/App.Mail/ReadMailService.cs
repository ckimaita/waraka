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
    SafeMessageRenderer renderer, IActiveAccountScope activeAccount) : IReadMailService
{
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
        return (await messages.GetByFolderAsync(id, request.Limit, cancellationToken)).Select(Project).ToArray();
    }, cancellationToken);

    public Task<MailMessageBody> LoadBodyAsync(string messageId, bool allowRemoteContent = false, CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        if (!long.TryParse(messageId, out var id)) throw new ProviderException(ProviderErrorKind.Local, "Invalid local message identity.");
        var identity = await identities.FindAsync(id, cancellationToken);
        if (identity is null || identity.AccountId != await AccountAsync(cancellationToken))
            throw new ProviderException(ProviderErrorKind.Local, "Message is unavailable in the active account.");
        var cached = await bodies.GetBodyAsync(id, cancellationToken);
        if (cached is not null && (cached.TextBody is not null || cached.HtmlBody is not null))
            return renderer.Render(new MessageContent(messageId, cached.TextBody, cached.HtmlBody, []), allowRemoteContent);
        if (identity.ServerId is null) throw new ProviderException(ProviderErrorKind.Local, "Message content is not cached.");
        var provider = await providers.CreateForAccountAsync(identity.AccountId, cancellationToken);
        await using var lifetime = provider as IAsyncDisposable;
        var content = await provider.FetchContentAsync(identity.ServerId, cancellationToken);
        var rendered = renderer.Render(content with { Id = messageId }, allowRemoteContent);
        await bodies.SaveBodyAsync(id, content.Text, content.Html, rendered.SanitizedHtml, null, cancellationToken);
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
        (m.Flags & 1) != 0 ? new HashSet<string> { "Seen" } : new HashSet<string>(), m.HasAttachments, m.Snippet);
}
