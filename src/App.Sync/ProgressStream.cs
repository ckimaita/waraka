using System.Threading.Channels;

namespace App.Sync;

public sealed class SyncProgressStream : ISyncProgressStream
{
	private readonly Channel<SyncProgress> channel = Channel.CreateUnbounded<SyncProgress>(new UnboundedChannelOptions { SingleReader = false, SingleWriter = false });

	public IAsyncEnumerable<SyncProgress> ReadAllAsync(CancellationToken cancellationToken = default) => channel.Reader.ReadAllAsync(cancellationToken);

	public ValueTask PublishAsync(SyncProgress progress, CancellationToken cancellationToken = default) => channel.Writer.WriteAsync(progress, cancellationToken);
}
