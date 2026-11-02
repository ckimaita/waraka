using System.Text.Json;
using App.Core.Accounts;
using App.Core.Providers;
using App.Core.Time;
using App.Data.Repositories;
using App.Data.Sqlite;
using NodaTime;

namespace App.Sync;

public sealed class DefaultSyncJobHandler(IMailProviderFactory providers, AccountRepository accounts,
    MailFolderRepository folders, MailReadRepository messages, SyncStateRepository cursors,
    PendingOperationRepository operations, OutboxRepository outbox,
    DurableJobState failures, RetryPolicy retry, IProviderErrorClassifier classifier,
    ISyncProgressStream progress, IAppClock clock, DraftRepository? drafts = null, AttachmentRepository? attachments = null, App.Core.Contacts.IAutomaticContactWorker? contactCapture = null, App.Core.Calendar.ICalendarReminderWorker? calendarReminders = null, App.Core.Library.ILibraryExtractionWorker? library = null) : ISyncJobHandler
{
    public async Task ExecuteAsync(SyncJob job, CancellationToken cancellationToken)
    {
        var failure = await failures.ReadAsync(job.Key, cancellationToken);
        if (failure.RetryAt > clock.GetCurrentInstant().ToUnixTimeMilliseconds()) return;
        try
        {
            if (job.Kind == SyncJobKind.LocalCalendarReminders) { if (calendarReminders is not null) await calendarReminders.ProcessAsync(cancellationToken); await failures.CompleteAsync(job.Key, cancellationToken); await PublishAsync(job, "completed", cancellationToken); return; }
            if (job.Kind == SyncJobKind.LibraryExtraction)
            {
                if (library is not null && job.CollectionKey is { } payload && JsonSerializer.Deserialize<App.Core.Library.LibraryWorkItem>(payload) is { } work && work.AccountId == job.AccountId && work.Key == job.Key) await library.ProcessAsync(work, cancellationToken);
                await failures.CompleteAsync(job.Key, cancellationToken); return;
            }
            if (job.Kind == SyncJobKind.ContactCapture)
            {
                if (contactCapture is not null) await contactCapture.ProcessAsync(job.AccountId, cancellationToken);
                await failures.CompleteAsync(job.Key, cancellationToken); await PublishAsync(job, "completed", cancellationToken); return;
            }
            var provider = await providers.CreateForAccountAsync(job.AccountId, cancellationToken);
            await using var lifetime = provider as IAsyncDisposable;
            await PublishAsync(job, "started", cancellationToken);
            switch (job.Kind)
            {
                case SyncJobKind.Account:
                case SyncJobKind.Folder:
                    await SyncMailAsync(job, provider, cancellationToken);
                    break;
                case SyncJobKind.PendingOperations:
                    foreach (var operation in await operations.GetPendingAsync(cancellationToken: cancellationToken, accountId: job.AccountId))
                    {
                        using var payload = JsonDocument.Parse(operation.PayloadJson);
                        if (operation.Kind == "flag")
                            await provider.SetFlagsAsync(operation.Target, payload.RootElement.GetProperty("flags").EnumerateArray().Select(e => e.GetString()!).ToHashSet(), cancellationToken);
                        else if (operation.Kind == "move")
                            await provider.MoveAsync(operation.Target, payload.RootElement.GetProperty("destination").GetString()!, cancellationToken);
                        else throw new ProviderException(ProviderErrorKind.Local, "Unsupported durable operation.");
                        await operations.MarkCompletedAsync(operation.Id, cancellationToken);
                    }
                    break;
                case SyncJobKind.Drafts:
                    if (drafts is null) throw new InvalidOperationException("Draft persistence is not configured.");
                    foreach (var draft in await drafts.PendingAsync(job.AccountId, cancellationToken))
                    {
                        if (draft.State == "deleting")
                        {
                            if (draft.ServerId is not null) await provider.SetFlagsAsync(draft.ServerId, new HashSet<string> { "Deleted", "Draft" }, cancellationToken);
                            await drafts.DeleteAsync(draft.Id, cancellationToken);
                        }
                        else
                        {
                            var saved = await provider.SaveDraftAsync(draft.ServerId, draft.RawMime, cancellationToken);
                            await drafts.MarkSyncedAsync(draft, saved, cancellationToken);
                        }
                    }
                    break;
                case SyncJobKind.Outbox:
                    foreach (var message in await outbox.GetPendingAsync(clock.GetCurrentInstant().ToUnixTimeMilliseconds(), cancellationToken: cancellationToken, accountId: job.AccountId))
                    {
                        // Claim before transport: an interrupted SMTP send is ambiguous and must never be replayed blindly.
                        if (!await outbox.ClaimAsync(message.Id, clock.GetCurrentInstant().ToUnixTimeMilliseconds(), cancellationToken)) continue;
                        try
                        {
                            await provider.SendAsync(message.RawMime ?? throw new InvalidOperationException(), cancellationToken);
                            await outbox.SetStateAsync(message.Id, "sent", null, cancellationToken, submittedUtc: clock.GetCurrentInstant().ToUnixTimeMilliseconds());
                        }
                        catch (ProviderException exception) when (exception.Kind != ProviderErrorKind.DeliveryUncertain)
                        {
                            await outbox.SetStateAsync(message.Id, "pending", exception.Kind.ToString(), CancellationToken.None);
                            throw;
                        }
                        catch
                        {
                            await outbox.SetStateAsync(message.Id, "needs_review", "SendOutcomeUnknown", CancellationToken.None);
                            throw;
                        }
                    }
                    break;
                default: throw new ProviderException(ProviderErrorKind.Local, "Unsupported sync job.");
            }
            await failures.CompleteAsync(job.Key, cancellationToken);
            await PublishAsync(job, "completed", cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            var attempts = failure.Attempts + 1;
            var decision = retry.Decide(exception, attempts);
            var next = decision.ShouldRetry ? clock.GetCurrentInstant().Plus(Duration.FromTimeSpan(decision.Delay)).ToUnixTimeMilliseconds() : long.MaxValue;
            await failures.FailAsync(job, attempts, next, classifier.Classify(exception).ToString(), cancellationToken);
            await PublishAsync(job, "error", cancellationToken, classifier.Classify(exception));
        }
    }

    private async Task SyncMailAsync(SyncJob job, IMailProvider provider, CancellationToken token)
    {
        var account = await accounts.GetByIdAsync(job.AccountId, token) ?? throw new ProviderException(ProviderErrorKind.Local, "Account unavailable.");
        var policy = AccountConfigSerializer.DeserializeSyncPolicy(account.SyncPolicyJson) ?? new AccountSyncPolicy();
        var folderPolicies = await folders.GetPoliciesAsync(job.AccountId, token);
        var available = (await provider.ListFoldersAsync(token)).Where(f => f.IsSelectable && (job.CollectionKey is null || job.CollectionKey == f.Id)).ToArray();
        var localIds = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var remote in available)
            localIds[remote.Id] = await folders.UpsertAsync(job.AccountId, remote.Id, remote.Role, null, null, null, null, token);
        await PublishAsync(job, "folders", token);
        foreach (var remote in available)
        {
            var local = localIds[remote.Id];
            var folderPolicy = folderPolicies.FirstOrDefault(f => f.Id == local);
            var mode = folderPolicy is null || folderPolicy.Mode == "inherit" ? policy.MirrorMode : folderPolicy.Mode;
            var days = folderPolicy is null || folderPolicy.Mode == "inherit" ? policy.WindowDays : folderPolicy.WindowDays;
            var since = clock.GetCurrentInstant().Minus(Duration.FromDays(days));
            var policyKey = "imap-policy-v1:" + mode + ":" + days.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var state = await cursors.GetAsync(job.AccountId, remote.Id, token);
            MailFolderChanges? delta = null;
            if (state is { Cursor: null, UidValidity: > 0, HighestModSequence: > 0 } && state.ETag == policyKey)
                delta = await provider.GetFolderChangesAsync(remote.Id, new(state.UidValidity.Value, state.UidNext, state.HighestModSequence), token);
            var snapshot = delta?.Snapshot ?? await provider.GetFolderSnapshotAsync(remote.Id, token);
            if (snapshot is not null) await messages.ReconcileServerMessagesAsync(local, snapshot.MessageIds, token);
            var known = await messages.GetKnownServerIdsAsync(local, token);
            async Task StoreHeadersAsync(IReadOnlyList<MessageHeader> headers)
            {
                foreach (var header in headers.Where(h => mode is "full" or "headers" || h.Date is null || h.Date >= since || known.Contains(h.Id)))
                {
                    var id = await messages.UpsertMessageAsync(local, header.Id, header.Subject, header.From, header.FromName, header.Date?.ToUnixTimeMilliseconds(), header.Size,
                        (header.Flags.Contains("Seen") ? 1 : 0) | (header.Flags.Contains("Flagged") ? 2 : 0) | (header.Flags.Contains("Answered") ? 4 : 0) | (header.Flags.Contains("Draft") ? 8 : 0) | (header.Flags.Contains("Deleted") ? 16 : 0), header.Attachments is { Count: > 0 }, "none", null, token, receivedUtc: header.Received?.ToUnixTimeMilliseconds(), providerLabels: header.ProviderLabels, captureFacts: header.CaptureFacts, to: header.To, cc: header.Cc);
                    if (attachments is not null && header.Attachments is { } knownParts) await attachments.IndexAsync(id, knownParts, token);
                    // Fetch bodies only within the mirror window; all network and SQLite work is on a background worker.
                    var cached = await messages.GetBodyAsync(id, token);
                    if (cached is null && mode != "headers" && (mode == "full" || header.Date is null || header.Date >= since))
                    {
                        try
                        {
                            var body = await provider.FetchContentAsync(header.Id, token);
                            await messages.SaveBodyAsync(id, body.Text, body.Html, null, JsonSerializer.Serialize(body.ReplyContext), token, body.Smime, body.StructuredData, body.StructuredStatus, body.DocumentCulture);
                            if (attachments is not null) await attachments.IndexAsync(id, body.Attachments, token);
                        }
                        catch (InvalidDataException) { /* Keep the header/part index for oversized content and continue the account sync. */ }
                    }
                }
            }
            if (delta is not null)
            {
                await StoreHeadersAsync(delta.Headers);
                await cursors.UpsertAsync(job.AccountId, remote.Id, uidValidity: snapshot?.Checkpoint?.UidValidity, uidNext: snapshot?.Checkpoint?.UidNext,
                    highestModSequence: snapshot?.Checkpoint?.HighestModSequence, etag: policyKey, cancellationToken: token);
                continue;
            }
            var cursor = state?.ETag == policyKey ? state.Cursor : null;
            while (true)
            {
                var headers = await provider.FetchHeadersAsync(remote.Id, 100, cursor, token);
                await StoreHeadersAsync(headers);
                if (headers.Count < 100) break;
                cursor = headers[^1].Id;
                await cursors.UpsertAsync(job.AccountId, remote.Id, cursor: cursor, etag: policyKey, cancellationToken: token);
            }
            await cursors.UpsertAsync(job.AccountId, remote.Id, uidValidity: snapshot?.Checkpoint?.UidValidity, uidNext: snapshot?.Checkpoint?.UidNext,
                highestModSequence: snapshot?.Checkpoint?.HighestModSequence, etag: policyKey, cancellationToken: token);
        }
        await cursors.UpsertAsync(job.AccountId, "account", cancellationToken: token);
    }

    private ValueTask PublishAsync(SyncJob job, string stage, CancellationToken token, ProviderErrorKind? error = null) => progress.PublishAsync(new(job.Key, job.AccountId, stage, 0, null, clock.GetCurrentInstant(), error), token);
}
