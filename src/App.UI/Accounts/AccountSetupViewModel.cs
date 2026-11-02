using System.ComponentModel;
using System.Runtime.CompilerServices;
using App.Core.Accounts;
using App.UI.Localization;

namespace App.UI.Accounts;

public sealed class AccountSetupViewModel(IAccountDiscovery discovery, IAccountSetupService accounts, IActiveAccountScope active, IGoogleMailAuthorization? authorization = null, App.Core.Storage.IAppPreferences? preferences = null, IAccountSyncStatusReader? syncStatus = null) : INotifyPropertyChanged
{
    private string email = "", name = "", host = "", smtpHost = "", user = "", smtpUser = "", secret = "", source = "", status = "AccountWelcome";
    private int port = 993, smtpPort = 587, windowDays = 90;
    private bool ssl = true, smtpSsl, busy, reviewing;
    private string authentication = "password";
    private string clientId = "", clientSecret = "";
    private string? oauthGrant;
    public string OAuthClientId { get => clientId; set => Set(ref clientId, value); }
    public string OAuthClientSecret { get => clientSecret; set => Set(ref clientSecret, value); }
    public Task SignInAsync(Func<Uri, Task> launchBrowser) => RunAsync(async token =>
    {
        if (authorization is null || !RequiresOAuth || !Host.Equals("imap.gmail.com", StringComparison.OrdinalIgnoreCase) || !SmtpHost.Equals("smtp.gmail.com", StringComparison.OrdinalIgnoreCase)) { StatusKey("AccountOAuthUnsupported"); return; }
        oauthGrant = await authorization.AuthorizeAsync(OAuthClientId.Trim(), OAuthClientSecret, launchBrowser, token);
        OAuthClientSecret = ""; StatusKey("AccountOAuthReady");
    });
    public Task ReconnectAsync(Func<Uri, Task> launchBrowser) => RunAsync(async token =>
    {
        if (SelectedAccount is not { } selected) return;
        await accounts.ReauthorizeAsync(selected.Id, launchBrowser, token); StatusKey("AccountOAuthReady");
    });
    private CancellationTokenSource? operation;
    private IReadOnlyList<AccountSummary> existing = [];
    private AccountSummary? selected;
    private IReadOnlyList<DiscoveredAccount> candidates = [];
    private DiscoveredAccount? candidate;
    private IReadOnlyList<FolderMirrorPolicy> folderPolicies = [];
    private FolderMirrorPolicy? selectedPolicy;
    public int MirrorModeIndex { get; set; } = 1;
    public int FolderModeIndex { get; set; }
    public int FolderWindowDays { get; set; } = 90;
    public IReadOnlyList<FolderMirrorPolicy> FolderPolicies { get => folderPolicies; private set => Set(ref folderPolicies, value); }
    public FolderMirrorPolicy? SelectedPolicy { get => selectedPolicy; set { Set(ref selectedPolicy, value); if (value is not null) { FolderModeIndex = value.Mode switch { "headers" => 1, "window" => 2, "full" => 3, _ => 0 }; FolderWindowDays = value.WindowDays; Changed(nameof(FolderModeIndex)); Changed(nameof(FolderWindowDays)); } } }
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Func<Task>? AccountChanged;
    public string Email { get => email; set => Set(ref email, value); }
    public string Name { get => name; set => Set(ref name, value); }
    public string Host { get => host; set => Set(ref host, value); }
    public string SmtpHost { get => smtpHost; set => Set(ref smtpHost, value); }
    public string User { get => user; set => Set(ref user, value); }
    public string SmtpUser { get => smtpUser; set => Set(ref smtpUser, value); }
    public string Secret { get => secret; set => Set(ref secret, value); }
    public string Source { get => source; private set => Set(ref source, value); }
    public int Port { get => port; set => Set(ref port, value); }
    public int SmtpPort { get => smtpPort; set => Set(ref smtpPort, value); }
    public int WindowDays { get => windowDays; set => Set(ref windowDays, value); }
    public bool Ssl { get => ssl; set => Set(ref ssl, value); }
    public bool SmtpSsl { get => smtpSsl; set => Set(ref smtpSsl, value); }
    public bool IsBusy { get => busy; private set { Set(ref busy, value); Changed(nameof(CanEdit)); } }
    public bool CanEdit => !IsBusy;
    public bool IsReviewing { get => reviewing; private set => Set(ref reviewing, value); }
    public bool RequiresOAuth => authentication == "oauth2";
    public IReadOnlyList<AccountSummary> Accounts { get => existing; private set => Set(ref existing, value); }
    public AccountSummary? SelectedAccount { get => selected; set { if (Set(ref selected, value)) { Changed(nameof(SelectedSyncStatus)); _ = RefreshSyncErrorAsync(); } } }
    private readonly Dictionary<long, (string Stage, App.Core.Providers.ProviderErrorKind? Error)> sync = [];
    private readonly HashSet<(long Account, string Job)> runningSync = [];
    private int syncVersion;
    public string SelectedSyncStatus
    {
        get
        {
            var state = SelectedAccount is { } account ? sync.GetValueOrDefault(account.Id) : default;
            var strings = ResourceLocalizationService.Shared;
            var stage = strings.GetString(state.Stage is "queued" or "started" or "folders" ? "StatusLoading" : state.Stage == "error" ? "StatusError" : state.Stage == "completed" ? "StatusReady" : "SyncStatusUnknown");
            return state.Error is { } error ? stage + " — " + strings.GetString("SyncError" + error) : stage;
        }
    }
    public void UpdateSyncStatus(long accountId, string stage, App.Core.Providers.ProviderErrorKind? error, string jobKey = "account")
    {
        if (stage is "queued" or "started" or "folders") runningSync.Add((accountId, jobKey));
        else runningSync.Remove((accountId, jobKey));
        var previous = sync.GetValueOrDefault(accountId);
        sync[accountId] = (runningSync.Any(job => job.Account == accountId) ? "started" : stage, error ?? previous.Error);
        if (SelectedAccount?.Id == accountId) { syncVersion++; Changed(nameof(SelectedSyncStatus)); if (stage == "completed") _ = RefreshSyncErrorAsync(); }
    }
    private async Task RefreshSyncErrorAsync()
    {
        var version = ++syncVersion;
        if (syncStatus is null || SelectedAccount is not { } account) return;
        try
        {
            var error = await Task.Run(() => syncStatus.GetOutstandingErrorAsync(account.Id));
            if (version != syncVersion || SelectedAccount?.Id != account.Id) return;
            var previous = sync.GetValueOrDefault(account.Id); sync[account.Id] = (previous.Stage, error); Changed(nameof(SelectedSyncStatus));
        }
        catch { /* Keep the last known redacted state if local status storage is temporarily unavailable. */ }
    }
    public IReadOnlyList<DiscoveredAccount> Candidates { get => candidates; private set => Set(ref candidates, value); }
    public DiscoveredAccount? Candidate { get => candidate; set { if (Set(ref candidate, value) && value is not null) Apply(value); } }
    public string Status => ResourceLocalizationService.Shared.GetString(status);
    public void RefreshCulture() { Changed(nameof(Status)); Changed(nameof(SelectedSyncStatus)); }
    public async Task LoadAsync() { Accounts = await accounts.ListAsync(); SelectedAccount = Accounts.FirstOrDefault(a => a.Id == active.AccountId); }
    public async Task SelectAsync()
    {
        if (SelectedAccount is not { } account) return;
        Cancel(); active.Select(account.Id); if (AccountChanged is { } changed) await changed();
        if (preferences is not null) await preferences.SetActiveAccountAsync(account.Id);
        var policy = await accounts.GetPolicyAsync(account.Id); WindowDays = policy.WindowDays; MirrorModeIndex = policy.MirrorMode switch { "headers" => 0, "full" => 2, _ => 1 }; Changed(nameof(MirrorModeIndex)); FolderPolicies = await accounts.GetFoldersAsync(account.Id);
    }
    public void Cancel() { operation?.Cancel(); Secret = ""; oauthGrant = null; OAuthClientSecret = ""; if (IsBusy || IsReviewing) StatusKey("AccountCancelled"); }
    public void Manual()
    {
        if (IsBusy) return;
        authentication = "password"; Changed(nameof(RequiresOAuth)); Source = ""; Candidates = []; Candidate = null;
        IsReviewing = true; User = Email; SmtpUser = Email; StatusKey("AccountReview");
    }
    public Task DiscoverAsync() => RunAsync(async token =>
    {
        IsReviewing = false; Secret = ""; Candidate = null; Candidates = []; Source = "";
        var result = await discovery.DiscoverAsync(Email.Trim(), token);
        if (result.RequiresGraph) { StatusKey("AccountGraphRequired"); return; }
        Candidates = result.Candidates; Candidate = Candidates.FirstOrDefault();
        if (Candidate is null) { authentication = "password"; Changed(nameof(RequiresOAuth)); IsReviewing = true; User = Email; SmtpUser = Email; StatusKey("AccountNoMatch"); }
        else { IsReviewing = true; StatusKey(RequiresOAuth ? "AccountOAuthRequired" : "AccountReview"); }
    });
    private void Apply(DiscoveredAccount value)
    {
        var config = value.Configuration; Host = config.Host; Port = config.Port; Ssl = config.UseSsl; User = config.UserName ?? Email;
        SmtpHost = config.SmtpHost ?? ""; SmtpPort = config.SmtpPort; SmtpSsl = config.SmtpUseSsl; SmtpUser = config.SmtpUserName ?? User;
        authentication = config.AuthenticationType; Changed(nameof(RequiresOAuth)); Source = value.Source;
    }
    private ImapAccountConfig Config() => new(Host.Trim(), Port, Ssl, User.Trim(), authentication, SmtpHost.Trim(), SmtpPort, SmtpSsl, SmtpUser.Trim());
    public Task TestAsync() => RunAsync(async token => { if (RequiresOAuth && oauthGrant is null) { StatusKey("AccountOAuthRequired"); return; } await accounts.TestAsync(Config(), RequiresOAuth ? oauthGrant! : Secret, token); StatusKey("AccountTestPassed"); });
    public Task SaveAsync() => RunAsync(async token =>
    {
        if (RequiresOAuth && oauthGrant is null) { StatusKey("AccountOAuthRequired"); return; }
        var id = await accounts.SaveAsync(Name.Trim(), Email.Trim(), Config(), RequiresOAuth ? oauthGrant! : Secret, new AccountSyncPolicy(WindowDays, MirrorMode: Mode), token);
        Secret = ""; oauthGrant = null; OAuthClientSecret = ""; active.Select(id); await LoadAsync(); IsReviewing = false; StatusKey("AccountSaved");
        if (preferences is not null) await preferences.SetActiveAccountAsync(id, token);
        if (AccountChanged is { } changed) await changed();
    });
    private string Mode => MirrorModeIndex switch { 0 => "headers", 2 => "full", _ => "window" };
    public Task SavePolicyAsync(bool folder) => RunAsync(async token =>
    {
        if (SelectedAccount is not { } account) return;
        var policy = folder && SelectedPolicy is { } selected ? selected with { Mode = FolderModeIndex switch { 1 => "headers", 2 => "window", 3 => "full", _ => "inherit" }, WindowDays = FolderWindowDays } : null;
        if (folder && policy is null) return;
        await accounts.SavePolicyAsync(account.Id, new(WindowDays, MirrorMode: Mode), policy, token); StatusKey("AccountPolicySaved");
        FolderPolicies = await accounts.GetFoldersAsync(account.Id);
    });
    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (IsBusy) return; operation?.Dispose(); operation = new(); IsBusy = true; StatusKey("StatusLoading");
        try { await action(operation.Token); }
        catch (OperationCanceledException) { StatusKey("AccountCancelled"); }
        catch (ArgumentException e) { StatusKey(e.Message is "AccountInvalidAddress" or "AccountInvalidSettings" or "AccountSecretRequired" or "AccountOAuthRegistrationRequired" or "AccountOAuthUnsupported" ? e.Message : "AccountSetupFailed"); }
        catch { StatusKey("AccountSetupFailed"); }
        finally { IsBusy = false; }
    }
    private void StatusKey(string key) { status = key; Changed(nameof(Status)); }
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        if (name is nameof(Email) or nameof(Host) or nameof(SmtpHost) or nameof(User) or nameof(SmtpUser) or nameof(Port) or nameof(SmtpPort) or nameof(Ssl) or nameof(SmtpSsl) or nameof(OAuthClientId)) oauthGrant = null;
        Changed(name); return true;
    }
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}
