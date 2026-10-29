using App.Core.Time;

namespace App.Sync;

public sealed class DefaultSyncJobHandler(ISyncProgressStream progressStream, IAppClock clock) : ISyncJobHandler
{
	public async Task ExecuteAsync(SyncJob job, CancellationToken cancellationToken)
	{
		await progressStream.PublishAsync(new SyncProgress(job.Key, job.AccountId, "started", 0, null, clock.GetCurrentInstant()), cancellationToken);
		await progressStream.PublishAsync(new SyncProgress(job.Key, job.AccountId, "completed", 1, 1, clock.GetCurrentInstant()), cancellationToken);
	}
}
