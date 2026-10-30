using App.Core.Providers;

namespace App.Mail;

/// <summary>
/// Startup-safe provider used until an account is configured.
/// </summary>
public sealed class UnavailableMailProvider : IMailProvider
{
    public ProviderCapabilities Capabilities => new(ProviderCapability.None);

    public Task TestConnectionAsync(CancellationToken cancellationToken = default) =>
        ThrowUnavailableAsync();

    public Task<IReadOnlyList<FolderInfo>> ListFoldersAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FolderInfo>>([]);

    public Task<IReadOnlyList<MessageHeader>> FetchHeadersAsync(string folderId, int limit, string? cursor = null, CancellationToken cancellationToken = default) =>
        ThrowUnavailableAsync<IReadOnlyList<MessageHeader>>();

    public Task<MessageContent> FetchContentAsync(string messageId, CancellationToken cancellationToken = default) =>
        ThrowUnavailableAsync<MessageContent>();

    public Task SetFlagsAsync(string messageId, IReadOnlySet<string> flags, CancellationToken cancellationToken = default) =>
        ThrowUnavailableAsync();

    public Task MoveAsync(string messageId, string destinationFolderId, CancellationToken cancellationToken = default) =>
        ThrowUnavailableAsync();

    public Task AppendAsync(string folderId, ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default) =>
        ThrowUnavailableAsync();

    public Task SendAsync(ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default) =>
        ThrowUnavailableAsync();

    private static Task ThrowUnavailableAsync() =>
        Task.FromException(new ProviderException(ProviderErrorKind.Local, "No mail account is configured."));

    private static Task<T> ThrowUnavailableAsync<T>() =>
        Task.FromException<T>(new ProviderException(ProviderErrorKind.Local, "No mail account is configured."));
}
