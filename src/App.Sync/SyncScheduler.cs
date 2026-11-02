using App.Core.Accounts;
using App.Core.Time;
using App.Data.Repositories;
using Microsoft.Extensions.Hosting;

namespace App.Sync;

public sealed class SyncScheduler(IJobQueue jobQueue, AccountRepository accounts, SyncStateRepository state, IAppClock clock, AutomaticContactRepository? capture = null, App.Core.Calendar.ICalendarReminderWorker? reminders = null, App.Core.Library.ILibraryExtractionWorker? library = null) : BackgroundService
{
    private long lastReminderCheck = long.MinValue;
    public Task EnqueueAsync(SyncJob job, CancellationToken cancellationToken = default) => jobQueue.EnqueueAsync(job, cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do { await RecoverAsync(stoppingToken); }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetCurrentInstant().ToUnixTimeMilliseconds(); if (reminders is not null && (lastReminderCheck == long.MinValue || now < lastReminderCheck || now - lastReminderCheck >= 30000)) { await EnqueueAsync(new("calendar.reminders", 0, SyncJobKind.LocalCalendarReminders), cancellationToken); lastReminderCheck = now; }
        if (capture is not null) await capture.GetAsync(cancellationToken);
        foreach (var account in await accounts.ListAsync(cancellationToken))
        {
            if (library is not null) foreach (var work in await library.FindPendingAsync(account.Id, cancellationToken)) await EnqueueAsync(new(work.Key, account.Id, SyncJobKind.LibraryExtraction, System.Text.Json.JsonSerializer.Serialize(work)), cancellationToken);
            if (account.Kind != AccountKinds.Imap) continue;
            var policy = AccountConfigSerializer.DeserializeSyncPolicy(account.SyncPolicyJson) ?? new AccountSyncPolicy();
            var last = await state.GetAsync(account.Id, "account", cancellationToken);
            if (last is null || last.UpdatedUtc + policy.SyncIntervalMinutes * 60000L <= clock.GetCurrentInstant().ToUnixTimeMilliseconds())
                await EnqueueAsync(new($"account:{account.Id}", account.Id, SyncJobKind.Account), cancellationToken);
            await EnqueueAsync(new($"operations:{account.Id}", account.Id, SyncJobKind.PendingOperations), cancellationToken);
            await EnqueueAsync(new($"drafts:{account.Id}", account.Id, SyncJobKind.Drafts), cancellationToken);
            await EnqueueAsync(new($"outbox:{account.Id}", account.Id, SyncJobKind.Outbox), cancellationToken);
            if (capture is not null && await capture.HasPendingAsync(account.Id, cancellationToken)) await EnqueueAsync(new($"contacts.capture:{account.Id}", account.Id, SyncJobKind.ContactCapture), cancellationToken);
        }
    }
}
