using App.Core.Providers;

namespace App.Core.Accounts;

public interface IAccountSyncStatusReader
{
    Task<ProviderErrorKind?> GetOutstandingErrorAsync(long accountId, CancellationToken cancellationToken = default);
}
