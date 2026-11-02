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
    private bool quickResyncEnabled;
    // A pinned self-signed certificate is injected only by the loopback integration-test assembly.
    internal System.Net.Security.RemoteCertificateValidationCallback? TestCertificateValidation { get; init; }

    public ProviderCapabilities Capabilities => new(!connected ? ProviderCapability.None :
        (client.Capabilities.HasFlag(MailKit.Net.Imap.ImapCapabilities.Idle) ? ProviderCapability.Idle : 0) |
        (client.Capabilities.HasFlag(MailKit.Net.Imap.ImapCapabilities.QuickResync) ? ProviderCapability.Qresync : 0) |
        (client.Capabilities.HasFlag(ImapCapabilities.GMailExt1) ? ProviderCapability.Labels : 0) | ProviderCapability.ServerSideSearch);

    public async Task TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FolderInfo>> ListFoldersAsync(CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken);
        var folders = new List<FolderInfo>();
        // LIST below a namespace such as INBOX. can omit the namespace's INBOX root.
        // IMAP guarantees INBOX independently of namespace enumeration.
        var discovered = new List<IMailFolder> { client.Inbox };
        foreach (var personal in client.PersonalNamespaces)
            discovered.AddRange(await client.GetFoldersAsync(personal, cancellationToken: cancellationToken));
        foreach (var folder in discovered.DistinctBy(f => f.FullName, StringComparer.Ordinal))
        {
            folders.Add(new FolderInfo(folder.FullName, folder.Name, folder.FullName.Equals(client.Inbox.FullName, StringComparison.OrdinalIgnoreCase) ? "inbox" : folder.Attributes.HasFlag(FolderAttributes.Drafts) ? "drafts" : folder.Attributes.HasFlag(FolderAttributes.Sent) ? "sent" : folder.Attributes.HasFlag(FolderAttributes.Trash) ? "trash" : folder.Attributes.HasFlag(FolderAttributes.Archive) ? "archive" : folder.Attributes.HasFlag(FolderAttributes.Junk) ? "junk" : null, !folder.Attributes.HasFlag(FolderAttributes.NoSelect)));
        }
        return folders;
    }

    public async Task<MailFolderSnapshot?> GetFolderSnapshotAsync(string folderId, CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken);
        var folder = await client.GetFolderAsync(folderId, cancellationToken);
        await folder.OpenAsync(FolderAccess.ReadOnly, cancellationToken);
        var checkpoint = Checkpoint(folder);
        var uids = await folder.SearchAsync(MailKit.Search.SearchQuery.NotDeleted, cancellationToken);
        return new MailFolderSnapshot(uids.Select(uid => ImapMessageIdentity.Create(folder.FullName, folder.UidValidity, uid.Id)).ToHashSet(StringComparer.Ordinal), checkpoint);
    }

    private static MailFolderCheckpoint Checkpoint(IMailFolder folder) => new(folder.UidValidity, folder.UidNext?.Id,
        folder.Supports(FolderFeature.ModSequences) && folder.HighestModSeq is > 0 and <= long.MaxValue ? (long)folder.HighestModSeq : null);

    public async Task<MailFolderChanges?> GetFolderChangesAsync(string folderId, MailFolderCheckpoint checkpoint, CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken);
        if (checkpoint.UidValidity is <= 0 or > uint.MaxValue || checkpoint.HighestModSequence is not > 0 ||
            !(client.Capabilities.HasFlag(ImapCapabilities.CondStore) || quickResyncEnabled)) return null;
        var folder = await client.GetFolderAsync(folderId, cancellationToken);
        try
        {
            if (quickResyncEnabled) await folder.OpenAsync(FolderAccess.ReadOnly, (uint)checkpoint.UidValidity, (ulong)checkpoint.HighestModSequence.Value, Array.Empty<UniqueId>(), cancellationToken);
            else await folder.OpenAsync(FolderAccess.ReadOnly, cancellationToken);
            var anchor = Checkpoint(folder);
            if (anchor.UidValidity != checkpoint.UidValidity || anchor.HighestModSequence is null || anchor.HighestModSequence < checkpoint.HighestModSequence) return null;
            var all = await folder.SearchAsync(MailKit.Search.SearchQuery.NotDeleted, cancellationToken);
            var changed = await folder.SearchAsync(MailKit.Search.SearchQuery.NotDeleted.And(MailKit.Search.SearchQuery.ChangedSince((ulong)checkpoint.HighestModSequence.Value)), cancellationToken);
            var headers = new List<MessageHeader>();
            var fields = MessageSummaryItems.InternalDate | MessageSummaryItems.Envelope | MessageSummaryItems.UniqueId | MessageSummaryItems.Flags | MessageSummaryItems.Size | MessageSummaryItems.BodyStructure;
            if (client.Capabilities.HasFlag(ImapCapabilities.GMailExt1)) fields |= MessageSummaryItems.GMailLabels;
            foreach (var page in changed.Chunk(100)) headers.AddRange(ProjectHeaders(folder, await folder.FetchAsync(page, CaptureRequest(fields), cancellationToken)));
            return new(new(all.Select(uid => ImapMessageIdentity.Create(folder.FullName, folder.UidValidity, uid.Id)).ToHashSet(StringComparer.Ordinal), anchor), headers);
        }
        catch (NotSupportedException) { return null; }
        catch (CommandException) { return null; } // Extension rejected: retain the existing full-scan path; transport failures still retry.
    }

    public async Task<bool> WaitForInboxChangeAsync(CancellationToken token = default)
    {
        await EnsureConnectedAsync(token);
        if (!client.Capabilities.HasFlag(MailKit.Net.Imap.ImapCapabilities.Idle)) return false;
        var inbox = client.Inbox;
        if (!inbox.IsOpen) await inbox.OpenAsync(FolderAccess.ReadOnly, token);
        using var done = new CancellationTokenSource(TimeSpan.FromMinutes(9));
        using var hardStop = new CancellationTokenSource();
        // TLS IDLE must finish DONE before cancellation tears down its transport.
        using var stopping = token.Register(() => { done.Cancel(); hardStop.CancelAfter(TimeSpan.FromSeconds(5)); });
        var changed = false;
        void Change() { changed = true; done.Cancel(); }
        EventHandler<EventArgs> count = (_, _) => Change();
        EventHandler<MessageEventArgs> expunged = (_, _) => Change();
        EventHandler<MessageFlagsChangedEventArgs> flags = (_, _) => Change();
        EventHandler<MessagesVanishedEventArgs> vanished = (_, _) => Change();
        inbox.CountChanged += count; inbox.MessageExpunged += expunged; inbox.MessageFlagsChanged += flags; inbox.MessagesVanished += vanished;
        try { await client.IdleAsync(done.Token, hardStop.Token); token.ThrowIfCancellationRequested(); return changed; }
        finally { inbox.CountChanged -= count; inbox.MessageExpunged -= expunged; inbox.MessageFlagsChanged -= flags; inbox.MessagesVanished -= vanished; }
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
        var labelFields = client.Capabilities.HasFlag(ImapCapabilities.GMailExt1) ? MessageSummaryItems.GMailLabels : MessageSummaryItems.None;
        var summaries = await folder.FetchAsync(selected, CaptureRequest(labelFields | MessageSummaryItems.InternalDate | MessageSummaryItems.Envelope | MessageSummaryItems.UniqueId | MessageSummaryItems.Flags | MessageSummaryItems.Size | MessageSummaryItems.BodyStructure), cancellationToken);
        return ProjectHeaders(folder, summaries);
    }

    private static FetchRequest CaptureRequest(MessageSummaryItems fields) => new(fields, new[] { "List-Id", "List-Unsubscribe", "Precedence", "Auto-Submitted" });
    private IReadOnlyList<MessageHeader> ProjectHeaders(IMailFolder folder, IEnumerable<IMessageSummary> summaries)
    {
        var labelFields = client.Capabilities.HasFlag(ImapCapabilities.GMailExt1) ? MessageSummaryItems.GMailLabels : MessageSummaryItems.None;
        return summaries
            .OrderByDescending(summary => summary.Index)
            .Select(summary => new MessageHeader(
                ImapMessageIdentity.Create(folder.FullName, folder.UidValidity, summary.UniqueId.Id),
                summary.Envelope?.InReplyTo,
                summary.Envelope?.Subject,
                summary.Envelope?.From?.Mailboxes.FirstOrDefault()?.Address,
                summary.Envelope?.Date is { } date ? Instant.FromDateTimeOffset(date) : null,
                summary.Size,
                (summary.Flags ?? MessageFlags.None).ToString().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase),
                Parts(summary), summary.Envelope?.From?.Mailboxes.FirstOrDefault()?.Name, summary.InternalDate is { } received ? Instant.FromDateTimeOffset(received) : null, labelFields != MessageSummaryItems.None ? summary.GMailLabels?.ToArray() : null, Contacts.ContactHeaderClassifier.Classify(summary.Fields.HasFlag(MessageSummaryItems.Headers) ? summary.Headers : null, summary.Envelope?.From?.Count == 1 && summary.Envelope.From[0] is MimeKit.MailboxAddress), summary.Envelope?.To?.Mailboxes.Take(256).Select(m => m.Address).ToArray(), summary.Envelope?.Cc?.Mailboxes.Take(256).Select(m => m.Address).ToArray()))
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
        using var message = await LoadBoundedMessageAsync(folder, new UniqueId(uid), cancellationToken);
        var protectedContent = message.Body is MimeKit.Cryptography.MultipartSigned or MimeKit.Cryptography.ApplicationPkcs7Mime;
        var smime = WindowsSmimeService.Inspect(message, cancellationToken, out var wasEncrypted);
        var text = message.TextBody;
        var html = message.HtmlBody;
        IReadOnlyList<App.Core.Library.StructuredMailData>? libraryData = null; string? libraryCulture = null; var libraryStatus = "protected";
        if (!wasEncrypted && smime is not (App.Core.Security.SmimeState.DecryptedUnsigned or App.Core.Security.SmimeState.CannotDecrypt or App.Core.Security.SmimeState.Unavailable))
        {
            try
            {
                var input = new App.Core.Library.ParsedLibraryMessage(0, 0, null, null, null, null, text ?? "", "", [], []);
                var prepared = App.Mail.Library.LibraryMessageParser.Prepare(input, html, new App.Mail.Rendering.SafeMessageRenderer());
                var blocks = prepared.StructuredData.ToList(); var totalCharacters = blocks.Sum(b => (long)b.Content.Length);
                foreach (var part in message.BodyParts.OfType<TextPart>().Where(p => p.ContentType.MimeType.Equals("text/calendar", StringComparison.OrdinalIgnoreCase)).Take(9))
                {
                    var content = part.Text; totalCharacters += content.Length;
                    if (blocks.Count >= 32 || totalCharacters > 262144) throw new App.Core.Library.ExtractionLimitException();
                    blocks.Add(new("ical", content, "mime-calendar:" + blocks.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }
                libraryData = blocks; libraryCulture = prepared.DocumentCulture; libraryStatus = "known";
            }
            catch (App.Core.Library.ExtractionLimitException) { libraryStatus = "limited"; }
        }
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
        var summary = (await folder.FetchAsync(new[] { new UniqueId(uid) }, MessageSummaryItems.BodyStructure, cancellationToken)).FirstOrDefault();
        var attachments = protectedContent
            ? message.Attachments.Take(500).Select((part, index) => new AttachmentInfo("smime:" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), part.ContentDisposition?.FileName ?? part.ContentType.Name, part.ContentType.MimeType, null)).ToArray()
            : summary is null ? [] : Parts(summary);
        return new MessageContent(messageId, text, html, attachments, new(message.ReplyTo.Mailboxes.Select(a => a.Address).ToArray(), message.To.Mailboxes.Select(a => a.Address).ToArray(), message.Cc.Mailboxes.Select(a => a.Address).ToArray(), message.MessageId, message.References.TakeLast(100).ToArray(), wasEncrypted), smime, libraryData, libraryCulture, libraryStatus);
    }

    public async Task SetFlagsAsync(string messageId, IReadOnlySet<string> flags, CancellationToken cancellationToken = default)
    {
        var (folder, uid) = await OpenMessageFolderAsync(messageId, cancellationToken);
        var value = MessageFlags.None;
        foreach (var flag in flags)
            if (Enum.TryParse<MessageFlags>(flag, true, out var parsed)) value |= parsed;
        await folder.SetFlagsAsync(uid, value, true, cancellationToken);
    }
    public async Task DownloadAttachmentAsync(string messageId, string partId, Stream destination, CancellationToken token = default)
    {
        await EnsureConnectedAsync(token);
        var identity = ImapMessageIdentity.Parse(messageId); var folder = await client.GetFolderAsync(identity.Folder, token);
        await folder.OpenAsync(FolderAccess.ReadOnly, token);
        if (folder.UidValidity != identity.Validity) throw new ProviderException(ProviderErrorKind.Conflict, "Folder identity changed.");
        if (partId.StartsWith("mime:", StringComparison.Ordinal))
        {
            var section = partId[5..];
            if (!System.Text.RegularExpressions.Regex.IsMatch(section, @"^\d+(\.\d+)*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1))) throw new InvalidDataException();
            const int maximum = 100 * 1024 * 1024;
            using var entityStream = new Rendering.BoundedMemoryStream(maximum + 65536);
            using (var headers = await folder.GetStreamAsync(new UniqueId(identity.Uid), section + ".MIME", 0, 65537, token))
            {
                using var boundedHeaders = new Rendering.BoundedMemoryStream(65536); await headers.CopyToAsync(boundedHeaders, token);
                var headerBytes = boundedHeaders.ToArray(); await entityStream.WriteAsync(headerBytes, token);
                if (!System.Text.Encoding.ASCII.GetString(headerBytes).EndsWith("\r\n\r\n", StringComparison.Ordinal)) await entityStream.WriteAsync(new byte[] { 13, 10 }, token);
            }
            using (var encoded = await folder.GetStreamAsync(new UniqueId(identity.Uid), section, 0, maximum + 1, token))
            {
                using var boundedBody = new Rendering.BoundedMemoryStream(maximum); await encoded.CopyToAsync(boundedBody, token); boundedBody.Position = 0; await boundedBody.CopyToAsync(entityStream, token);
            }
            entityStream.Position = 0; using var entity = await MimeEntity.LoadAsync(entityStream, token);
            if (entity is MimePart mime && mime.Content is not null) await mime.Content.DecodeToAsync(destination, token);
            else if (entity is MessagePart nestedPart && nestedPart.Message is not null) await nestedPart.Message.WriteToAsync(destination, token);
            else throw new InvalidDataException();
            return;
        }
        using var message = await LoadBoundedMessageAsync(folder, new UniqueId(identity.Uid), token);
        if (partId.StartsWith("smime:", StringComparison.Ordinal))
        {
            var state = WindowsSmimeService.Inspect(message, token);
            if (state is App.Core.Security.SmimeState.Unavailable or App.Core.Security.SmimeState.CannotDecrypt) throw new InvalidDataException("Protected attachment unavailable.");
            partId = partId[6..];
        }
        if (!int.TryParse(partId, out var index) || index < 0) throw new FileNotFoundException();
        var attachment = message.Attachments.ElementAtOrDefault(index) ?? throw new FileNotFoundException();
        if (attachment is MimePart part && part.Content is not null) await part.Content.DecodeToAsync(destination, token);
        else if (attachment is MessagePart nested && nested.Message is not null) await nested.Message.WriteToAsync(destination, token);
        else throw new InvalidDataException();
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
        if (TestCertificateValidation is not null) smtp.ServerCertificateValidationCallback = TestCertificateValidation;
        try
        {
            await smtp.ConnectAsync(options.SmtpHost, options.SmtpPort, options.SmtpUseSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, cancellationToken);
            var secret = await accessTokenFactory(cancellationToken);
            var smtpUser = options.SmtpUserName ?? options.UserName ?? throw new ProviderException(ProviderErrorKind.Authentication, "An SMTP username is required.");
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
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try { if (client.IsConnected) await client.DisconnectAsync(true, timeout.Token); }
        catch (Exception error) when (error is IOException or OperationCanceledException or ProtocolException) { /* Best-effort protocol shutdown; always release the transport. */ }
        finally { client.Dispose(); }
    }

    private async Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (client.IsConnected && client.IsAuthenticated) return;
        connected = false;
        if (TestCertificateValidation is not null) client.ServerCertificateValidationCallback = TestCertificateValidation;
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
            if (client.Capabilities.HasFlag(ImapCapabilities.QuickResync))
            {
                try { await client.EnableQuickResyncAsync(cancellationToken); quickResyncEnabled = true; }
                catch (NotSupportedException) { quickResyncEnabled = false; }
                catch (CommandException) { quickResyncEnabled = false; }
            }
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

    private static async Task<MimeMessage> LoadBoundedMessageAsync(IMailFolder folder, UniqueId uid, CancellationToken token)
    {
        const int maximum = 100 * 1024 * 1024;
        using var source = await folder.GetStreamAsync(uid, 0, maximum + 1, token);
        using var bounded = new Rendering.BoundedMemoryStream(maximum);
        await source.CopyToAsync(bounded, token); bounded.Position = 0;
        return await MimeMessage.LoadAsync(bounded, token);
    }
    private static AttachmentInfo[] Parts(IMessageSummary summary)
    {
        // Inner metadata of a protected message becomes available only after bounded body retrieval.
        if (summary.Body?.ContentType.MimeType is "multipart/signed" or "application/pkcs7-mime" or "application/x-pkcs7-mime") return [];
        return summary.Attachments.Take(500).Select(part => new AttachmentInfo("mime:" + part.PartSpecifier, part.FileName, part.ContentType.MimeType, null)).ToArray();
    }
}
