using System.Threading.Channels;

namespace App.Sync;

public sealed class SyncProgressStream : ISyncProgressStream
{
    private readonly Channel<SyncProgress> channel = Channel.CreateBounded<SyncProgress>(new BoundedChannelOptions(256) { SingleReader = false, SingleWriter = false, FullMode = BoundedChannelFullMode.DropOldest });

    public IAsyncEnumerable<SyncProgress> ReadAllAsync(CancellationToken cancellationToken = default) => channel.Reader.ReadAllAsync(cancellationToken);

    public ValueTask PublishAsync(SyncProgress progress, CancellationToken cancellationToken = default) => channel.Writer.WriteAsync(progress, cancellationToken);
}
