using App.Core.Accounts;
using App.Core.Security;
using App.Data.Models;
using App.Data.Repositories;

namespace App.Mail.Accounts;

public sealed class AccountService(AccountRepository accountRepository, ISecretStore secretStore)
{
    public async Task<long> AddImapAccountAsync(
        string displayName,
        string email,
        ImapAccountConfig config,
        string secret,
        AccountSyncPolicy? policy = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);

        if (!config.IsValid)
        {
            throw new ArgumentException("The IMAP account configuration is invalid.", nameof(config));
        }

        var secretRef = $"account:{Guid.NewGuid():N}:secret";
        await secretStore.SetAsync(secretRef, secret, cancellationToken).ConfigureAwait(false);

        var configJson = AccountConfigSerializer.SerializeImapConfig(config);
        var syncPolicyJson = AccountConfigSerializer.SerializeSyncPolicy(policy ?? new AccountSyncPolicy());

        try
        {
            return await accountRepository.AddAsync(
            displayName,
            AccountKinds.Imap,
            email,
            configJson,
            secretRef,
            syncPolicyJson,
            cancellationToken).ConfigureAwait(false);
        }
        catch { await secretStore.RemoveAsync(secretRef, CancellationToken.None).ConfigureAwait(false); throw; }
    }

    public Task<IReadOnlyList<AccountRecord>> ListAccountsAsync(CancellationToken cancellationToken = default) =>
        accountRepository.ListAsync(cancellationToken);

    public Task<AccountRecord?> GetAccountAsync(long id, CancellationToken cancellationToken = default) =>
        accountRepository.GetByIdAsync(id, cancellationToken);

    public async Task<bool> RemoveAccountAsync(long id, CancellationToken cancellationToken = default)
    {
        var account = await accountRepository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (account is null) return false;

        await secretStore.RemoveAsync(account.SecretReference, cancellationToken).ConfigureAwait(false);
        return await accountRepository.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
    }
}
