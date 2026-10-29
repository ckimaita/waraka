using App.Core.Mail;
using App.Core.Providers;
using App.Core.Time;

namespace App.Mail;

public sealed class ReadMailService(
	IMailProvider provider,
	IAppClock clock) : IReadMailService
{
	public async Task<IReadOnlyList<MailFolder>> LoadFoldersAsync(CancellationToken cancellationToken = default)
	{
		var folders = await provider.ListFoldersAsync(cancellationToken);
		return folders.Select(folder => new MailFolder(folder.Id, folder.Name, folder.Role, folder.IsSelectable)).ToArray();
	}

	public async Task<IReadOnlyList<MailMessage>> LoadWindowAsync(MailWindowRequest request, CancellationToken cancellationToken = default)
	{
		var headers = await provider.FetchHeadersAsync(request.FolderId, request.Limit, request.Cursor, cancellationToken);
		return headers.Select(header => new MailMessage(header.Id, request.FolderId, header.ThreadId, header.Subject, header.From, header.Date, header.Size, header.Flags, false, null)).ToArray();
	}

	public async Task<MailMessageBody> LoadBodyAsync(string messageId, CancellationToken cancellationToken = default)
	{
		var content = await provider.FetchContentAsync(messageId, cancellationToken);
		return new MailMessageBody(content.Id, content.Text, content.Html, content.Attachments.Select(a => new MailAttachment(a.Id, a.FileName, a.ContentType, a.Size)).ToArray());
	}

	public Task<IReadOnlyList<MailMessage>> SearchAsync(string query, int limit = 100, CancellationToken cancellationToken = default) =>
		throw new ProviderException(ProviderErrorKind.Local, "Search requires the local message index and is not available until an account is configured.");
}
