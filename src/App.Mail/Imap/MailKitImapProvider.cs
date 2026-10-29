using App.Core.Mail;
using App.Core.Providers;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using MimeKit;
using NodaTime;

namespace App.Mail.Imap;

public sealed class MailKitImapProvider(ImapConnectionOptions options, Func<CancellationToken, Task<string>> accessTokenFactory) : IMailProvider, IAsyncDisposable
{
    private readonly ImapClient client = new();
    private bool connected;

    public ProviderCapabilities Capabilities => new(!connected ? ProviderCapability.None :
        (client.Capabilities.HasFlag(MailKit.Net.Imap.ImapCapabilities.Idle) ? ProviderCapability.Idle : 0) |
        (client.Capabilities.HasFlag(MailKit.Net.Imap.ImapCapabilities.QuickResync) ? ProviderCapability.Qresync : 0) |
        ProviderCapability.ServerSideSearch);

    public async Task TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FolderInfo>> ListFoldersAsync(CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken);
        var folders = new List<FolderInfo>();
        foreach (var folder in await client.GetFoldersAsync(client.PersonalNamespaces[0], cancellationToken: cancellationToken))
        {
            folders.Add(new FolderInfo(folder.FullName, folder.Name, folder.Attributes.HasFlag(FolderAttributes.Inbox) ? "inbox" : folder.Attributes.HasFlag(FolderAttributes.Drafts) ? "drafts" : folder.Attributes.HasFlag(FolderAttributes.Sent) ? "sent" : folder.Attributes.HasFlag(FolderAttributes.Trash) ? "trash" : null, !folder.Attributes.HasFlag(FolderAttributes.NoSelect)));
        }
        return folders;
    }

    public async Task<MailFolderSnapshot?> GetFolderSnapshotAsync(string folderId, CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken);
        var folder = await client.GetFolderAsync(folderId, cancellationToken);
        await folder.OpenAsync(FolderAccess.ReadOnly, cancellationToken);
        var uids = await folder.SearchAsync(MailKit.Search.SearchQuery.NotDeleted, cancellationToken);
        return new MailFolderSnapshot(uids.Select(uid => ImapMessageIdentity.Create(folder.FullName, folder.UidValidity, uid.Id)).ToHashSet(StringComparer.Ordinal));
    }

    public async Task<IReadOnlyList<MessageHeader>> FetchHeadersAsync(string folderId, int limit, string? cursor = null, CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(limit));
        await EnsureConnectedAsync(cancellationToken);
        var folder = await client.GetFolderAsync(folderId, cancellationToken);
        await folder.OpenAsync(FolderAccess.ReadOnly, cancellationToken);
        var uids = await folder.SearchAsync(MailKit.Search.SearchQuery.NotDeleted, cancellationToken);
        uint? beforeUid = null;
        if (cursor is not null)
        {
            var before = ImapMessageIdentity.Parse(cursor);
            if (before.Folder == folder.FullName && before.Validity == folder.UidValidity) beforeUid = before.Uid;
        }
        var selected = uids.Where(uid => beforeUid is null || uid.Id < beforeUid.Value).OrderByDescending(uid => uid.Id).Take(limit).ToArray();
        if (selected.Length == 0) return [];
        var summaries = await folder.FetchAsync(selected, MessageSummaryItems.Envelope | MessageSummaryItems.UniqueId | MessageSummaryItems.Flags | MessageSummaryItems.Size, cancellationToken);
        return summaries
            .OrderByDescending(summary => summary.Index)
            .Select(summary => new MessageHeader(
                ImapMessageIdentity.Create(folder.FullName, folder.UidValidity, summary.UniqueId.Id),
                summary.Envelope?.InReplyTo,
                summary.Envelope?.Subject,
                summary.Envelope?.From?.Mailboxes.FirstOrDefault()?.Address,
                summary.Envelope?.Date is { } date ? Instant.FromDateTimeOffset(date) : null,
                summary.Size,
                (summary.Flags ?? MessageFlags.None).ToString().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase)))
            .ToArray();
    }

    public async Task<MessageContent> FetchContentAsync(string messageId, CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken);
        var identity = ImapMessageIdentity.Parse(messageId);
        var folder = await client.GetFolderAsync(identity.Folder, cancellationToken);
        await folder.OpenAsync(FolderAccess.ReadOnly, cancellationToken);
        if (folder.UidValidity != identity.Validity) throw new ProviderException(ProviderErrorKind.Conflict, "The server folder identity changed.");
        var uid = identity.Uid;
        var message = await folder.GetMessageAsync(new UniqueId(uid), cancellationToken);
        var text = message.TextBody;
        var html = message.HtmlBody;
        if (html is not null)
        {
            using var document = await new AngleSharp.Html.Parser.HtmlParser().ParseDocumentAsync(html, cancellationToken);
            var images = message.BodyParts.OfType<MimePart>().Where(p => p.ContentId is not null && p.ContentType.MediaType == "image").Take(16);
            long total = 0;
            foreach (var image in images)
            {
                try
                {
                    using var stream = new App.Mail.Rendering.BoundedMemoryStream(App.Mail.Rendering.InlineImagePolicy.MaximumBytes);
                    if (image.Content is null) continue;
                    await image.Content.DecodeToAsync(stream, cancellationToken);
                    var data = stream.ToArray(); total += data.Length;
                    var mime = image.ContentType.MimeType.ToLowerInvariant();
                    if (total > 20 * 1024 * 1024 || !App.Mail.Rendering.InlineImagePolicy.IsSafe(mime, data)) continue;
                    foreach (var node in document.QuerySelectorAll("img").Where(n => n.GetAttribute("src") == "cid:" + image.ContentId))
                        node.SetAttribute("src", "data:" + mime + ";base64," + Convert.ToBase64String(data));
                }
                catch (InvalidDataException) { }
            }
            html = document.Body?.InnerHtml;
        }
        var attachments = message.Attachments.Select((part, index) => new AttachmentInfo(index.ToString(), (part as MimePart)?.FileName, part.ContentType.MimeType, (part as MimePart)?.Content?.Stream?.Length)).ToArray();
        return new MessageContent(messageId, text, html, attachments);
    }

    public async Task SetFlagsAsync(string messageId, IReadOnlySet<string> flags, CancellationToken cancellationToken = default)
    {
        var (folder, uid) = await OpenMessageFolderAsync(messageId, cancellationToken);
        var value = MessageFlags.None;
        foreach (var flag in flags)
            if (Enum.TryParse<MessageFlags>(flag, true, out var parsed)) value |= parsed;
        await folder.SetFlagsAsync(uid, value, true, cancellationToken);
    }
    public async Task MoveAsync(string messageId, string destinationFolderId, CancellationToken cancellationToken = default)
    {
        var (folder, uid) = await OpenMessageFolderAsync(messageId, cancellationToken);
        var destination = await client.GetFolderAsync(destinationFolderId, cancellationToken);
        await folder.MoveToAsync(uid, destination, cancellationToken);
    }

    private async Task<(IMailFolder Folder, UniqueId Uid)> OpenMessageFolderAsync(string messageId, CancellationToken cancellationToken)
    {
        await EnsureConnectedAsync(cancellationToken);
        var identity = ImapMessageIdentity.Parse(messageId);
        var folder = await client.GetFolderAsync(identity.Folder, cancellationToken);
        await folder.OpenAsync(FolderAccess.ReadWrite, cancellationToken);
        if (folder.UidValidity != identity.Validity) throw new ProviderException(ProviderErrorKind.Conflict, "The server folder identity changed.");
        return (folder, new UniqueId(identity.Uid));
    }

    public async Task<string> SaveDraftAsync(string? previousServerId, ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default)
    {
        var descriptor = (await ListFoldersAsync(cancellationToken)).FirstOrDefault(f => f.Role == "drafts")
            ?? throw new ProviderException(ProviderErrorKind.Local, "The server does not identify a Drafts folder.");
        var folder = await client.GetFolderAsync(descriptor.Id, cancellationToken);
        await folder.OpenAsync(FolderAccess.ReadWrite, cancellationToken);
        using var message = await MimeMessage.LoadAsync(new MemoryStream(rawMessage.ToArray()), cancellationToken);
        // A persisted MIME Message-Id identifies a revision, so retrying a completed APPEND is safe.
        var revisionId = message.MessageId ?? throw new ProviderException(ProviderErrorKind.Local, "Draft revision identity is required.");
        var existing = await folder.SearchAsync(MailKit.Search.SearchQuery.HeaderContains("Message-Id", revisionId), cancellationToken);
        UniqueId? saved = existing.LastOrDefault();
        if (saved is null || !saved.Value.IsValid) saved = await folder.AppendAsync(message, MessageFlags.Draft, cancellationToken);
        if (saved is null) throw new ProviderException(ProviderErrorKind.Server, "The server did not return a draft identity.");
        var identity = ImapMessageIdentity.Create(folder.FullName, folder.UidValidity, saved.Value.Id);
        if (previousServerId is not null && previousServerId != identity)
        {
            var previous = ImapMessageIdentity.Parse(previousServerId);
            if (previous.Folder == folder.FullName && previous.Validity == folder.UidValidity)
                await folder.AddFlagsAsync(new UniqueId(previous.Uid), MessageFlags.Deleted, true, cancellationToken);
        }
        return identity;
    }

    public async Task AppendAsync(string folderId, ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken);
        var folder = await client.GetFolderAsync(folderId, cancellationToken);
        await folder.AppendAsync(MimeMessage.Load(new MemoryStream(rawMessage.ToArray())), cancellationToken: cancellationToken);
    }

    public async Task SendAsync(ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(options.SmtpHost) || options.SmtpPort is < 1 or > 65535)
            throw new ProviderException(ProviderErrorKind.Local, "SMTP configuration is required.");
        using var message = await MimeMessage.LoadAsync(new MemoryStream(rawMessage.ToArray()), cancellationToken);
        var sender = message.From.Mailboxes.Single();
        var recipients = message.To.Mailboxes.Concat(message.Cc.Mailboxes).Concat(message.Bcc.Mailboxes).DistinctBy(a => a.Address).ToArray();
        message.Bcc.Clear();
        using var smtp = new MailKit.Net.Smtp.SmtpClient();
        try
        {
            await smtp.ConnectAsync(options.SmtpHost, options.SmtpPort, options.SmtpUseSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, cancellationToken);
            var secret = await accessTokenFactory(cancellationToken);
            var smtpUser = options.UserName ?? throw new ProviderException(ProviderErrorKind.Authentication, "An SMTP username is required.");
            if (options.AuthenticationType.Equals("password", StringComparison.OrdinalIgnoreCase)) await smtp.AuthenticateAsync(smtpUser, secret, cancellationToken);
            else await smtp.AuthenticateAsync(new SaslMechanismOAuth2(smtpUser, secret), cancellationToken);
        }
        catch (ProviderException) { throw; }
        catch (AuthenticationException exception) { throw new ProviderException(ProviderErrorKind.Authentication, "SMTP authentication failed.", exception); }
        catch (Exception exception) when (exception is IOException or System.Net.Sockets.SocketException or TimeoutException)
        { throw new ProviderException(ProviderErrorKind.Network, "SMTP connection failed before transmission.", exception); }
        try { await smtp.SendAsync(FormatOptions.Default, message, sender, recipients, cancellationToken); }
        catch (MailKit.Net.Smtp.SmtpCommandException exception) { throw new ProviderException(ProviderErrorKind.Server, "SMTP rejected the message.", exception); }
        catch (Exception exception) { throw new ProviderException(ProviderErrorKind.DeliveryUncertain, "SMTP delivery outcome is unknown.", exception); }
        // Acceptance has already been confirmed; a disconnect error must not cause retransmission.
        try { await smtp.DisconnectAsync(true, cancellationToken); } catch (IOException) { }

    }

    public async ValueTask DisposeAsync()
    {
        try { if (client.IsConnected) await client.DisconnectAsync(true); }
        finally { client.Dispose(); }
    }

    private async Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (connected) return;
        try
        {
            await client.ConnectAsync(options.Host, options.Port, options.UseSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, cancellationToken);
            var token = await accessTokenFactory(cancellationToken);
            var userName = options.UserName ?? throw new ProviderException(ProviderErrorKind.Authentication, "An IMAP username is required.");
            if (string.Equals(options.AuthenticationType, "password", StringComparison.OrdinalIgnoreCase))
            {
                await client.AuthenticateAsync(userName, token, cancellationToken);
            }
            else if (string.Equals(options.AuthenticationType, "oauth2", StringComparison.OrdinalIgnoreCase))
            {
                await client.AuthenticateAsync(new SaslMechanismOAuth2(userName, token), cancellationToken);
            }
            else
            {
                throw new ProviderException(ProviderErrorKind.Local, $"Unsupported IMAP authentication type '{options.AuthenticationType}'.");
            }
            connected = true;
        }
        catch (AuthenticationException exception)
        {
            throw new ProviderException(ProviderErrorKind.Authentication, "IMAP authentication failed.", exception);
        }
        catch (ServiceNotConnectedException exception)
        {
            throw new ProviderException(ProviderErrorKind.Network, "The IMAP server could not be reached.", exception);
        }
        catch (CommandException exception)
        {
            throw new ProviderException(ProviderErrorKind.Server, "The IMAP server rejected the request.", exception);
        }
    }
}
