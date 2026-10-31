using App.Core.Accounts;
using App.Core.Providers;
using App.Data.Models;
using App.Data.Repositories;
using Microsoft.Extensions.Hosting;

namespace App.Sync;

/// <summary>One independent Inbox IDLE connection per configured account; durable polling remains authoritative.</summary>
public sealed class ImapPushScheduler(AccountRepository accounts, IMailProviderFactory providers, IJobQueue queue) : BackgroundService
{
    private sealed record Watch(AccountRecord Configuration, CancellationTokenSource Stop, Task Running);
    private readonly Dictionary<long, Watch> watches = [];
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        try
        {
            do { await ReconcileAsync(stoppingToken); }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally
        {
            foreach (var watch in watches.Values) await watch.Stop.CancelAsync();
            await Task.WhenAll(watches.Values.Select(w => w.Running));
            foreach (var watch in watches.Values) watch.Stop.Dispose();
            watches.Clear();
        }
    }
    private async Task ReconcileAsync(CancellationToken token)
    {
        var configured = (await accounts.ListAsync(token)).Where(a => a.Kind == AccountKinds.Imap && AccountConfigSerializer.DeserializeImapConfig(a.ConfigJson)?.IsValid == true).ToDictionary(a => a.Id);
        foreach (var id in watches.Keys.ToArray())
            if (!configured.TryGetValue(id, out var account) || account.ConfigJson != watches[id].Configuration.ConfigJson || account.SecretReference != watches[id].Configuration.SecretReference)
            {
                var removed = watches[id]; await removed.Stop.CancelAsync(); await removed.Running; removed.Stop.Dispose(); watches.Remove(id);
            }
        foreach (var account in configured.Values)
        {
            if (watches.ContainsKey(account.Id)) continue;
            var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            watches.Add(account.Id, new(account, stop, WatchAsync(account.Id, stop.Token)));
        }
    }
    private async Task WatchAsync(long accountId, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var provider = await providers.CreateForAccountAsync(accountId, token);
                await using var lifetime = provider as IAsyncDisposable;
                await provider.TestConnectionAsync(token);
                if (!provider.Capabilities.Supports(ProviderCapability.Idle)) return;
                while (!token.IsCancellationRequested)
                {
                    if (await provider.WaitForInboxChangeAsync(token))
                        await queue.EnqueueAsync(new($"account:{accountId}", accountId, SyncJobKind.Account), token);
                    await Task.Delay(250, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                // No exception text reaches logs; normal polling owns account error reporting/backoff.
                try { await Task.Delay(TimeSpan.FromMinutes(error is ProviderException { Kind: ProviderErrorKind.Authentication } ? 5 : 1), token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            }
        }
    }
}
