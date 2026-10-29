using App.Core.Providers;

namespace App.Mail;

public sealed class AccountScopedMailProvider(IMailProviderFactory factory) : IMailProvider
{
	public ProviderCapabilities Capabilities =>
		new(ProviderCapability.Idle | ProviderCapability.Qresync | ProviderCapability.ServerSideSearch);

	public async Task TestConnectionAsync(CancellationToken cancellationToken = default)
	{
		var provider = await factory.GetDefaultProviderAsync(cancellationToken).ConfigureAwait(false);
		await provider.TestConnectionAsync(cancellationToken).ConfigureAwait(false);
	}

	public async Task<IReadOnlyList<FolderInfo>> ListFoldersAsync(CancellationToken cancellationToken = default)
	{
		var provider = await factory.GetDefaultProviderAsync(cancellationToken).ConfigureAwait(false);
		return await provider.ListFoldersAsync(cancellationToken).ConfigureAwait(false);
	}

	public async Task<IReadOnlyList<MessageHeader>> FetchHeadersAsync(string folderId, int limit, string? cursor = null, CancellationToken cancellationToken = default)
	{
		var provider = await factory.GetDefaultProviderAsync(cancellationToken).ConfigureAwait(false);
		return await provider.FetchHeadersAsync(folderId, limit, cursor, cancellationToken).ConfigureAwait(false);
	}

	public async Task<MessageContent> FetchContentAsync(string messageId, CancellationToken cancellationToken = default)
	{
		var provider = await factory.GetDefaultProviderAsync(cancellationToken).ConfigureAwait(false);
		return await provider.FetchContentAsync(messageId, cancellationToken).ConfigureAwait(false);
	}

	public async Task SetFlagsAsync(string messageId, IReadOnlySet<string> flags, CancellationToken cancellationToken = default)
	{
		var provider = await factory.GetDefaultProviderAsync(cancellationToken).ConfigureAwait(false);
		await provider.SetFlagsAsync(messageId, flags, cancellationToken).ConfigureAwait(false);
	}

	public async Task MoveAsync(string messageId, string destinationFolderId, CancellationToken cancellationToken = default)
	{
		var provider = await factory.GetDefaultProviderAsync(cancellationToken).ConfigureAwait(false);
		await provider.MoveAsync(messageId, destinationFolderId, cancellationToken).ConfigureAwait(false);
	}

	public async Task AppendAsync(string folderId, ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default)
	{
		var provider = await factory.GetDefaultProviderAsync(cancellationToken).ConfigureAwait(false);
		await provider.AppendAsync(folderId, rawMessage, cancellationToken).ConfigureAwait(false);
	}

	public async Task SendAsync(ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default)
	{
		var provider = await factory.GetDefaultProviderAsync(cancellationToken).ConfigureAwait(false);
		await provider.SendAsync(rawMessage, cancellationToken).ConfigureAwait(false);
	}
}
