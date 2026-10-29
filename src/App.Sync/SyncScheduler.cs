using App.Core.Time;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace App.Sync;

public sealed class SyncScheduler(
	IJobQueue jobQueue,
	IAppClock clock,
	ILogger<SyncScheduler> logger) : BackgroundService
{
	private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
	private readonly HashSet<string> queuedKeys = [];
	private readonly object gate = new();

	public Task EnqueueAsync(SyncJob job, CancellationToken cancellationToken = default)
	{
		lock (gate)
		{
			if (!queuedKeys.Add(job.Key))
			{
				return Task.CompletedTask;
			}
		}

		return EnqueueCoreAsync(job, cancellationToken);
	}

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		await EnqueueRecoveryAsync(stoppingToken);
		using var timer = new PeriodicTimer(Interval);
		while (await timer.WaitForNextTickAsync(stoppingToken))
		{
			await EnqueueRecoveryAsync(stoppingToken);
		}
	}

	private async Task EnqueueRecoveryAsync(CancellationToken cancellationToken)
	{
		logger.LogDebug("Sync recovery scan started at {OccurredAt}", clock.GetCurrentInstant());
		await Task.CompletedTask;
	}

	private async Task EnqueueCoreAsync(SyncJob job, CancellationToken cancellationToken)
	{
		try
		{
			await jobQueue.EnqueueAsync(job, cancellationToken);
		}
		catch
		{
			lock (gate)
			{
				queuedKeys.Remove(job.Key);
			}
			throw;
		}
	}
}
