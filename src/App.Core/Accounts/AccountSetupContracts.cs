namespace App.Core.Accounts;

public sealed record DiscoveredAccount(ImapAccountConfig Configuration, string Source);
public sealed record AccountDiscoveryResult(IReadOnlyList<DiscoveredAccount> Candidates, bool RequiresGraph = false);

public interface IAccountDiscovery
{
    Task<AccountDiscoveryResult> DiscoverAsync(string email, CancellationToken token = default);
}

public interface IAccountSetupService
{
    Task ReauthorizeAsync(long accountId, Func<Uri, Task> launchBrowser, CancellationToken token = default) => Task.FromException(new NotSupportedException());
    Task<AccountSyncPolicy> GetPolicyAsync(long accountId, CancellationToken token = default) => Task.FromResult(new AccountSyncPolicy());
    Task<IReadOnlyList<FolderMirrorPolicy>> GetFoldersAsync(long accountId, CancellationToken token = default) => Task.FromResult<IReadOnlyList<FolderMirrorPolicy>>([]);
    Task SavePolicyAsync(long accountId, AccountSyncPolicy policy, FolderMirrorPolicy? folder = null, CancellationToken token = default) => Task.FromException(new NotSupportedException());
    Task<IReadOnlyList<AccountSummary>> ListAsync(CancellationToken token = default);
    Task TestAsync(ImapAccountConfig config, string secret, CancellationToken token = default);
    Task<long> SaveAsync(string name, string email, ImapAccountConfig config, string secret, AccountSyncPolicy policy, CancellationToken token = default);
}
public sealed record FolderMirrorPolicy(long Id, string Name, string Mode, int WindowDays);
