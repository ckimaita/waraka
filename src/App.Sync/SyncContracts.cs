using App.Core.Providers;
using NodaTime;

namespace App.Sync;

public enum SyncJobKind
{
    Account,
    Folder,
    Calendar,
    Contacts,
    PendingOperations,
    Outbox,
    Drafts,
    ContactCapture,
    LocalCalendarReminders,
    LibraryExtraction,
}

public sealed record SyncJob(string Key, long AccountId, SyncJobKind Kind, string? CollectionKey = null);
public sealed record SyncProgress(string JobKey, long AccountId, string Stage, int Completed, int? Total, Instant OccurredAt, ProviderErrorKind? ErrorKind = null);
public sealed record RetryDecision(bool ShouldRetry, TimeSpan Delay, int Attempt);

public interface IJobQueue
{
    Task EnqueueAsync(SyncJob job, CancellationToken cancellationToken = default);
}

public interface ISyncJobHandler
{
    Task ExecuteAsync(SyncJob job, CancellationToken cancellationToken);
}

public interface ISyncProgressStream
{
    IAsyncEnumerable<SyncProgress> ReadAllAsync(CancellationToken cancellationToken = default);
    ValueTask PublishAsync(SyncProgress progress, CancellationToken cancellationToken = default);
}

public interface IProviderErrorClassifier
{
    ProviderErrorKind Classify(Exception exception);
}
