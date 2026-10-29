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

	public ProviderCapabilities Capabilities => new(ProviderCapability.Idle | ProviderCapability.Qresync | ProviderCapability.ServerSideSearch);

	public async Task TestConnectionAsync(CancellationToken cancellationToken = default)
	{
		await EnsureConnectedAsync(cancellationToken);
	}

	public async Task<IReadOnlyList<FolderInfo>> ListFoldersAsync(CancellationToken cancellationToken = default)
	{
		await EnsureConnectedAsync(cancellationToken);
		var folders = new List<FolderInfo>();
		foreach (var folder in client.GetFolders(client.PersonalNamespaces[0], cancellationToken: cancellationToken))
		{
			folders.Add(new FolderInfo(folder.FullName, folder.Name, folder.Attributes.HasFlag(FolderAttributes.Inbox) ? "inbox" : null, !folder.Attributes.HasFlag(FolderAttributes.NoSelect)));
		}
		return folders;
	}

	public async Task<IReadOnlyList<MessageHeader>> FetchHeadersAsync(string folderId, int limit, string? cursor = null, CancellationToken cancellationToken = default)
	{
		if (limit is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(limit));
		await EnsureConnectedAsync(cancellationToken);
		var folder = await client.GetFolderAsync(folderId, cancellationToken);
		await folder.OpenAsync(FolderAccess.ReadOnly, cancellationToken);
		var end = folder.Count;
		var start = Math.Max(0, end - limit);
		var summaries = await folder.FetchAsync(start, Math.Max(start, end - 1), MessageSummaryItems.Envelope | MessageSummaryItems.UniqueId | MessageSummaryItems.Flags | MessageSummaryItems.Size, cancellationToken);
		return summaries
			.OrderByDescending(summary => summary.Index)
			.Select(summary => new MessageHeader(
				summary.UniqueId.Id.ToString(),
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
		if (!uint.TryParse(messageId, out var uid)) throw new ProviderException(ProviderErrorKind.Local, "The message identifier is not a valid IMAP UID.");
		var folder = client.Inbox;
		await folder.OpenAsync(FolderAccess.ReadOnly, cancellationToken);
		var message = await folder.GetMessageAsync(new UniqueId(uid), cancellationToken);
		var text = message.TextBody;
		var html = message.HtmlBody;
		var attachments = message.Attachments.Select((part, index) => new AttachmentInfo(index.ToString(), (part as MimePart)?.FileName, part.ContentType.MimeType, (part as MimePart)?.Content?.Stream?.Length)).ToArray();
		return new MessageContent(messageId, text, html, attachments);
	}

	public async Task SetFlagsAsync(string messageId, IReadOnlySet<string> flags, CancellationToken cancellationToken = default) => throw new NotSupportedException("Folder context is required for flag updates.");
	public async Task MoveAsync(string messageId, string destinationFolderId, CancellationToken cancellationToken = default) => throw new NotSupportedException("Folder context is required for moves.");

	public async Task AppendAsync(string folderId, ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default)
	{
		await EnsureConnectedAsync(cancellationToken);
		var folder = await client.GetFolderAsync(folderId, cancellationToken);
		await folder.AppendAsync(MimeMessage.Load(new MemoryStream(rawMessage.ToArray())), cancellationToken: cancellationToken);
	}

	public async Task SendAsync(ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default) => throw new NotSupportedException("SMTP sending belongs to the write-mail slice.");

	public async ValueTask DisposeAsync()
	{
		if (connected) await client.DisconnectAsync(true);
		client.Dispose();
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
