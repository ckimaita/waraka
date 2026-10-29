using System.Collections.Concurrent;
using BusyBee.Queue;
using Microsoft.Extensions.DependencyInjection;

namespace App.Sync;

public sealed class BusyBeeJobQueue(IBackgroundQueue queue, IServiceScopeFactory scopeFactory) : IJobQueue
{
    private readonly ConcurrentDictionary<string, byte> running = new();
    public async Task EnqueueAsync(SyncJob job, CancellationToken cancellationToken = default)
    {
        if (!running.TryAdd(job.Key, 0)) return;
        try
        {
            await queue.Enqueue(async (_, _, token) =>
            {
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<ISyncJobHandler>().ExecuteAsync(job, token);
                }
                finally { running.TryRemove(job.Key, out _); }
            }, cancellationToken);
        }
        catch { running.TryRemove(job.Key, out _); throw; }
    }
}
