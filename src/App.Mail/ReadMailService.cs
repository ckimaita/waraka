using App.Core.Mail;
using App.Core.Accounts;
using App.Core.Providers;
using App.Data.Repositories;
using App.Mail.Rendering;
using NodaTime;

namespace App.Mail;

public sealed class ReadMailService(
	IMailProvider provider,
	AccountRepository accountRepository,
	MailFolderRepository folderRepository,
	MessageRepository messageRepository,
	MailReadRepository readRepository,
	SafeMessageRenderer renderer,
	IActiveAccountScope? activeAccountScope = null) : IReadMailService
{
	public async Task<IReadOnlyList<MailFolder>> LoadFoldersAsync(CancellationToken cancellationToken = default)
	{
		var accounts = await accountRepository.ListAsync(cancellationToken).ConfigureAwait(false);
		if (accounts.Count > 0)
		{
			var accountId = activeAccountScope?.AccountId is { } selectedId && accounts.Any(account => account.Id == selectedId)
				? selectedId
				: accounts[0].Id;
			var localFolders = await folderRepository.GetForAccountAsync(accountId, cancellationToken).ConfigureAwait(false);
			if (localFolders.Count > 0)
			{
				return localFolders
					.Select(f => new MailFolder(f.Id.ToString(), f.ServerPath, f.Role, true, f.UnreadCount))
					.ToArray();
			}

			try
			{
				var remoteFolders = await provider.ListFoldersAsync(cancellationToken).ConfigureAwait(false);
				if (remoteFolders.Count > 0)
				{
					var result = new List<MailFolder>();
					foreach (var rf in remoteFolders)
					{
						var folderId = await folderRepository.UpsertAsync(
							accountId, rf.Name, rf.Role, null, null, null, null, cancellationToken).ConfigureAwait(false);
						result.Add(new MailFolder(folderId.ToString(), rf.Name, rf.Role, rf.IsSelectable));
					}
					return result;
				}
			}
			catch (ProviderException)
			{
				// Graceful degradation when offline or unconfigured
			}
		}

		try
		{
			var folders = await provider.ListFoldersAsync(cancellationToken).ConfigureAwait(false);
			return folders
				.Select(folder => new MailFolder(folder.Id, folder.Name, folder.Role, folder.IsSelectable))
				.ToArray();
		}
		catch
		{
			return [];
		}
	}

	public async Task<IReadOnlyList<MailMessage>> LoadWindowAsync(MailWindowRequest request, CancellationToken cancellationToken = default)
	{
		if (long.TryParse(request.FolderId, out var folderDbId))
		{
			var localMessages = await messageRepository.GetByFolderAsync(folderDbId, request.Limit, cancellationToken).ConfigureAwait(false);
			if (localMessages.Count > 0)
			{
				return localMessages
					.Select(m => new MailMessage(
						m.Id.ToString(),
						request.FolderId,
						null,
						m.Subject,
						m.FromAddress,
						m.DateUtc is { } date ? Instant.FromUnixTimeMilliseconds(date) : null,
						m.Size,
						new HashSet<string>(),
						m.HasAttachments,
						m.Snippet))
					.ToArray();
			}
		}

		var headers = await provider.FetchHeadersAsync(request.FolderId, request.Limit, request.Cursor, cancellationToken).ConfigureAwait(false);
		return headers
			.Select(header => new MailMessage(
				header.Id,
				request.FolderId,
				header.ThreadId,
				header.Subject,
				header.From,
				header.Date,
				header.Size,
				header.Flags,
				false,
				header.Subject))
			.ToArray();
	}

	public async Task<MailMessageBody> LoadBodyAsync(string messageId, bool allowRemoteContent = false, CancellationToken cancellationToken = default)
	{
		if (long.TryParse(messageId, out var id))
		{
			var cached = await readRepository.GetBodyAsync(id, cancellationToken).ConfigureAwait(false);
			if (cached is not null && (cached.HtmlBody is not null || cached.TextBody is not null))
			{
				return renderer.Render(new MessageContent(messageId, cached.TextBody, cached.HtmlBody, []), allowRemoteContent);
			}
		}

		var content = await provider.FetchContentAsync(messageId, cancellationToken).ConfigureAwait(false);
		var rendered = renderer.Render(content, allowRemoteContent);

		if (long.TryParse(messageId, out var msgId))
		{
			await readRepository.SaveBodyAsync(
				msgId, content.Text, content.Html, rendered.SanitizedHtml, null, cancellationToken).ConfigureAwait(false);
		}

		return rendered;
	}

	public async Task<IReadOnlyList<MailMessage>> SearchAsync(string query, int limit = 100, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(query)) return [];

		var results = await messageRepository.SearchAsync(query, limit, cancellationToken).ConfigureAwait(false);
		return results
			.Select(m => new MailMessage(
				m.Id.ToString(),
				m.FolderId.ToString(),
				null,
				m.Subject,
				m.FromAddress,
				m.DateUtc is { } date ? Instant.FromUnixTimeMilliseconds(date) : null,
				m.Size,
				new HashSet<string>(),
				m.HasAttachments,
				m.Snippet))
			.ToArray();
	}
}
