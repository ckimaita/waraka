using App.Core.Accounts;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace App.Mail.Accounts;

public sealed class AccountSetupService(AccountService accounts, App.Data.Repositories.AccountRepository repository, App.Data.Repositories.MailFolderRepository folders, IGoogleMailAuthorization authorization, App.Core.Security.ISecretStore secrets) : IAccountSetupService
{
    public async Task ReauthorizeAsync(long accountId, Func<Uri, Task> launchBrowser, CancellationToken token = default)
    {
        var account = await repository.GetByIdAsync(accountId, token) ?? throw new ArgumentException();
        var config = AccountConfigSerializer.DeserializeImapConfig(account.ConfigJson) ?? throw new ArgumentException();
        if (config.AuthenticationType != "oauth2") throw new ArgumentException();
        var old = GoogleMailAuthorization.Parse(await secrets.GetAsync(account.SecretReference, token) ?? "");
        var grant = await authorization.AuthorizeAsync(old.ClientId, old.ClientSecret, launchBrowser, token);
        await TestAsync(config, grant, token); await secrets.SetAsync(account.SecretReference, grant, token);
    }
    public Task<AccountSyncPolicy> GetPolicyAsync(long accountId, CancellationToken token = default) => Task.Run(async () => AccountConfigSerializer.DeserializeSyncPolicy((await repository.GetByIdAsync(accountId, token))?.SyncPolicyJson ?? "") ?? new(), token);
    public Task<IReadOnlyList<FolderMirrorPolicy>> GetFoldersAsync(long accountId, CancellationToken token = default) => Task.Run(() => folders.GetPoliciesAsync(accountId, token), token);
    public Task SavePolicyAsync(long accountId, AccountSyncPolicy policy, FolderMirrorPolicy? folder = null, CancellationToken token = default) => folder is null ? repository.SavePolicyAsync(accountId, policy, token) : folders.SavePolicyAsync(accountId, folder, token);
    public Task<IReadOnlyList<AccountSummary>> ListAsync(CancellationToken token = default) => Task.Run<IReadOnlyList<AccountSummary>>(async () =>
        (await accounts.ListAccountsAsync(token)).Select(a => new AccountSummary(a.Id, a.DisplayName, a.Kind, a.Email)).ToArray(), token);

    public Task TestAsync(ImapAccountConfig config, string secret, CancellationToken token = default) => Task.Run(async () =>
    {
        if (!config.IsValid || Uri.CheckHostName(config.Host) == UriHostNameType.Unknown || Uri.CheckHostName(config.SmtpHost ?? "") == UriHostNameType.Unknown || config.SmtpPort is < 1 or > 65535)
            throw new ArgumentException("AccountInvalidSettings");
        if (string.IsNullOrWhiteSpace(secret)) throw new ArgumentException("AccountSecretRequired");
        if (config.AuthenticationType == "oauth2")
        {
            if (!config.Host.Equals("imap.gmail.com", StringComparison.OrdinalIgnoreCase) || !string.Equals(config.SmtpHost, "smtp.gmail.com", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("AccountOAuthUnsupported");
            secret = authorization.SetupAccessToken(secret);
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var imap = new ImapClient();
        await imap.ConnectAsync(config.Host, config.Port, config.UseSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, timeout.Token);
        if (config.AuthenticationType == "password") await imap.AuthenticateAsync(config.UserName!, secret, timeout.Token);
        else await imap.AuthenticateAsync(new SaslMechanismOAuth2(config.UserName!, secret), timeout.Token);
        using var smtp = new SmtpClient();
        await smtp.ConnectAsync(config.SmtpHost!, config.SmtpPort, config.SmtpUseSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, timeout.Token);
        if (config.AuthenticationType == "password") await smtp.AuthenticateAsync((config.SmtpUserName ?? config.UserName)!, secret, timeout.Token);
        else await smtp.AuthenticateAsync(new SaslMechanismOAuth2((config.SmtpUserName ?? config.UserName)!, secret), timeout.Token);
        await smtp.DisconnectAsync(true, timeout.Token); await imap.DisconnectAsync(true, timeout.Token);
    }, token);

    public Task<long> SaveAsync(string name, string email, ImapAccountConfig config, string secret, AccountSyncPolicy policy, CancellationToken token = default) => Task.Run(async () =>
    {
        if (!MailboxAddress.TryParse(email, out var address) || address.Address != email.Trim()) throw new ArgumentException("AccountInvalidAddress");
        await TestAsync(config, secret, token);
        return await accounts.AddImapAccountAsync(string.IsNullOrWhiteSpace(name) ? email : name, email, config, secret, policy, token);
    }, token);
}
