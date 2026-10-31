using App.Core.Accounts;
using App.Core.Providers;
using App.Core.Security;
using App.Data.Repositories;
using App.Mail.Imap;

namespace App.Mail;

public sealed class MailProviderFactory(
    AccountRepository accountRepository,
    ISecretStore secretStore,
    IActiveAccountScope? activeAccountScope = null, IGoogleMailAuthorization? authorization = null) : IMailProviderFactory
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<long, SemaphoreSlim> connectionSlots = new();
    public async Task<IMailProvider> CreateForAccountAsync(long accountId, CancellationToken cancellationToken = default)
    {
        var account = await accountRepository.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false)
            ?? throw new ProviderException(ProviderErrorKind.Local, $"Account {accountId} was not found.");

        if (!string.Equals(account.Kind, AccountKinds.Imap, StringComparison.OrdinalIgnoreCase))
        {
            throw new ProviderException(ProviderErrorKind.Local, $"Unsupported account provider kind '{account.Kind}'.");
        }

        var config = AccountConfigSerializer.DeserializeImapConfig(account.ConfigJson)
            ?? throw new ProviderException(ProviderErrorKind.Local, "Invalid account configuration JSON.");

        if (!config.IsValid) throw new ProviderException(ProviderErrorKind.Local, "Invalid account configuration.");

        var options = new ImapConnectionOptions(config.Host, config.Port, config.UseSsl, config.UserName, config.AuthenticationType, config.SmtpHost, config.SmtpPort, config.SmtpUseSsl, config.SmtpUserName);
        var secretRef = account.SecretReference;

        var slots = connectionSlots.GetOrAdd(accountId, _ => new SemaphoreSlim(4, 4));
        await slots.WaitAsync(cancellationToken);
        try
        {
            return new LeasedMailProvider(new MailKitImapProvider(options, async ct =>
            {
                if (config.AuthenticationType == "oauth2" && authorization is not null)
                {
                    if (!config.Host.Equals("imap.gmail.com", StringComparison.OrdinalIgnoreCase) || !string.Equals(config.SmtpHost, "smtp.gmail.com", StringComparison.OrdinalIgnoreCase)) throw new ProviderException(ProviderErrorKind.Authentication, "AccountOAuthUnsupported");
                    return await authorization.GetAccessTokenAsync(secretRef, ct);
                }
                var secret = await secretStore.GetAsync(secretRef, ct).ConfigureAwait(false);
                return secret ?? throw new ProviderException(ProviderErrorKind.Authentication, "Secret for account was not found.");
            }), () => slots.Release());
        }
        catch { slots.Release(); throw; }
    }

    public async Task<IMailProvider> GetDefaultProviderAsync(CancellationToken cancellationToken = default)
    {
        var accounts = (await accountRepository.ListAsync(cancellationToken).ConfigureAwait(false)).Where(a => a.Kind == AccountKinds.Imap).ToArray();
        if (accounts.Length == 0)
        {
            return new UnavailableMailProvider();
        }

        var accountId = activeAccountScope?.AccountId;
        if (accountId is null || accounts.All(account => account.Id != accountId.Value))
        {
            accountId = accounts[0].Id;
        }

        return await CreateForAccountAsync(accountId.Value, cancellationToken).ConfigureAwait(false);
    }
}
