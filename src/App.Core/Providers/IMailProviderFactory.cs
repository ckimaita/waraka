namespace App.Core.Providers;

public interface IMailProviderFactory
{
    Task<IMailProvider> CreateForAccountAsync(long accountId, CancellationToken cancellationToken = default);
    Task<IMailProvider> GetDefaultProviderAsync(CancellationToken cancellationToken = default);
}
