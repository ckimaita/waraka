using App.Core.Accounts;
using App.Core.Mail;
using App.Core.Providers;
using App.Data.Repositories;

namespace App.Mail;

public sealed class AttachmentService(AttachmentRepository attachments, AttachmentBlobRepository blobs, IMailProviderFactory providers, IActiveAccountScope active, IImageThumbnailer? thumbnails = null) : IAttachmentService
{
    public Task<AttachmentPage> QueryAsync(AttachmentQuery query, CancellationToken token = default) => Task.Run(async () =>
    {
        if (active.AccountId is not { } id) return new AttachmentPage([], 0);
        var page = await attachments.QueryAsync(id, query, token); var rows = new List<AttachmentOccurrence>();
        foreach (var row in page.Items) rows.Add(row.IsCached && row.TypeGroup == "images" ? row with { Thumbnail = await PreviewAsync(row.Id, false, token) } : row);
        return active.AccountId == id ? page with { Items = rows } : new AttachmentPage([], 0);
    }, token);

    public Task<byte[]?> PreviewAsync(long id, bool download = false, CancellationToken token = default) => Task.Run<byte[]?>(async () =>
    {
        if (thumbnails is null || active.AccountId is not { } account) return null;
        var item = await attachments.FindAsync(account, id, token);
        if (item?.MimeType is not ("image/png" or "image/jpeg") || item.Size > 10_485_760) return null;
        if (item.Hash is null && download)
        {
            using var target = new Rendering.BoundedMemoryStream(10_485_760); await CopyToAsync(id, target, token);
            item = await attachments.FindAsync(account, id, token);
        }
        if (item?.Hash is not { } hash || active.AccountId != account) return null;
        var cached = await attachments.GetThumbnailAsync(hash, token); if (cached is not null) return cached;
        if (item.Size > 10_485_760) return null;
        var data = await blobs.GetAsync(hash, token); if (data is null) return null;
        var png = await thumbnails.CreateAsync(data, item.MimeType!, token);
        if (png is not null) await attachments.CacheThumbnailAsync(hash, png, token);
        return active.AccountId == account ? png : null;
    }, token);

    public Task CopyToAsync(long id, Stream destination, CancellationToken token = default) => Task.Run(async () =>
    {
        var account = active.AccountId ?? throw new InvalidOperationException();
        var stored = await attachments.FindAsync(account, id, token) ?? throw new FileNotFoundException();
        var hash = stored.Hash;
        if (hash is null)
        {
            if (stored.ServerId is null) throw new FileNotFoundException();
            var provider = await providers.CreateForAccountAsync(account, token); await using var lifetime = provider as IAsyncDisposable;
            using var content = new Rendering.BoundedMemoryStream((int)blobs.MaximumAttachmentBytes);
            await provider.DownloadAttachmentAsync(stored.ServerId, stored.PartId, content, token);
            content.Position = 0; hash = await blobs.StoreAsync(content, content.Length, token);
            bool attached;
            try
            {
                attached = await attachments.AttachBlobAsync(account, id, hash, content.Length, token);
            }
            catch { await blobs.ReleaseAsync(hash, CancellationToken.None); throw; }
            if (!attached)
            {
                await blobs.ReleaseAsync(hash, CancellationToken.None);
                hash = (await attachments.FindAsync(account, id, token))?.Hash ?? throw new FileNotFoundException();
            }
        }
        // Re-check ownership after a download/account removal; captured account prevents cross-account reads.
        if (active.AccountId != account || await attachments.FindAsync(account, id, token) is null) throw new FileNotFoundException();
        await blobs.CopyToAsync(hash, destination, token);
    }, token);
}
