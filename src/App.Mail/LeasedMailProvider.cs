using App.Core.Providers;

namespace App.Mail;

/// <summary>Holds one account connection slot until all provider work and protocol shutdown finish.</summary>
internal sealed class LeasedMailProvider(IMailProvider inner, Action release) : IMailProvider, IAsyncDisposable
{
    private int disposed;
    public ProviderCapabilities Capabilities => inner.Capabilities;
    public Task TestConnectionAsync(CancellationToken cancellationToken = default) => inner.TestConnectionAsync(cancellationToken);
    public Task<bool> WaitForInboxChangeAsync(CancellationToken token = default) => inner.WaitForInboxChangeAsync(token);
    public Task<IReadOnlyList<FolderInfo>> ListFoldersAsync(CancellationToken cancellationToken = default) => inner.ListFoldersAsync(cancellationToken);
    public Task<MailFolderSnapshot?> GetFolderSnapshotAsync(string folderId, CancellationToken cancellationToken = default) => inner.GetFolderSnapshotAsync(folderId, cancellationToken);
    public Task<IReadOnlyList<MessageHeader>> FetchHeadersAsync(string folderId, int limit, string? cursor = null, CancellationToken cancellationToken = default) => inner.FetchHeadersAsync(folderId, limit, cursor, cancellationToken);
    public Task<MessageContent> FetchContentAsync(string messageId, CancellationToken cancellationToken = default) => inner.FetchContentAsync(messageId, cancellationToken);
    public Task DownloadAttachmentAsync(string messageId, string partId, Stream destination, CancellationToken token = default) => inner.DownloadAttachmentAsync(messageId, partId, destination, token);
    public Task<string> SaveDraftAsync(string? previousServerId, ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default) => inner.SaveDraftAsync(previousServerId, rawMessage, cancellationToken);
    public Task SetFlagsAsync(string messageId, IReadOnlySet<string> flags, CancellationToken cancellationToken = default) => inner.SetFlagsAsync(messageId, flags, cancellationToken);
    public Task MoveAsync(string messageId, string destinationFolderId, CancellationToken cancellationToken = default) => inner.MoveAsync(messageId, destinationFolderId, cancellationToken);
    public Task AppendAsync(string folderId, ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default) => inner.AppendAsync(folderId, rawMessage, cancellationToken);
    public Task SendAsync(ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default) => inner.SendAsync(rawMessage, cancellationToken);
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        try { if (inner is IAsyncDisposable lifetime) await lifetime.DisposeAsync(); }
        finally { release(); }
    }
}
