using BusyBee.Queue;
using Microsoft.Extensions.DependencyInjection;

namespace App.Sync;

public sealed class BusyBeeJobQueue(IBackgroundQueue queue, IServiceScopeFactory scopeFactory) : IJobQueue
{
	public Task EnqueueAsync(SyncJob job, CancellationToken cancellationToken = default) => queue.Enqueue(async (_, _, token) =>
	{
		await using var scope = scopeFactory.CreateAsyncScope();
		var handler = scope.ServiceProvider.GetRequiredService<ISyncJobHandler>();
		await handler.ExecuteAsync(job, token);
	}, cancellationToken);
}
