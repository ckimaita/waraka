using App.Sync;
using BusyBee;
using BusyBee.Queue;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace App.Sync.Tests;

public sealed class QueueLifetimeTests
{
    [Fact]
    public async Task DuplicateRunningJobsCollapseAndKeyCanBeQueuedAgainAfterCompletion()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddBusyBee(options => { options.Capacity = 4; options.OverflowStrategy = OverflowStrategy.Wait; }, processor => processor.ParallelJobsCount = 1);
        var counter = new Counter(); builder.Services.AddSingleton(counter); builder.Services.AddScoped<ISyncJobHandler, Handler>();
        builder.Services.AddSingleton<IJobQueue, BusyBeeJobQueue>();
        using var host = builder.Build(); await host.StartAsync();
        try
        {
            var queue = host.Services.GetRequiredService<IJobQueue>(); var job = new SyncJob("same", 1, SyncJobKind.Account);
            await queue.EnqueueAsync(job); await counter.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await queue.EnqueueAsync(job); Assert.Equal(1, counter.Count);
            counter.Release.TrySetResult();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (counter.Count < 2) { await Task.Delay(10, timeout.Token); if (counter.Count < 2) await queue.EnqueueAsync(job, timeout.Token); }
            Assert.Equal(2, counter.Count);
        }
        finally { await host.StopAsync(); }
    }
    private sealed class Counter
    {
        public int Count;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private sealed class Handler(Counter counter) : ISyncJobHandler
    {
        public async Task ExecuteAsync(SyncJob job, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref counter.Count) == 1)
            {
                counter.Started.TrySetResult(); await counter.Release.Task.WaitAsync(cancellationToken);
            }
        }
    }
}
