using App.Core.Accounts;
using App.UI.Accounts;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.VisualTree;
using Avalonia.LogicalTree;

namespace App.UI.HeadlessTests;

public sealed class AccountSetupTests
{
    [Fact]
    public void SyncStatusKeepsAccountsSeparateAndTracksOverlappingJobs()
    {
        var model = new AccountSetupViewModel(new Discovery(), new Service(), new ActiveAccountScope());
        model.SelectedAccount = new(1, "First", "imap", "first@example.test");
        model.UpdateSyncStatus(1, "started", null, "account:1"); model.UpdateSyncStatus(1, "started", null, "drafts:1");
        model.UpdateSyncStatus(1, "completed", null, "drafts:1");
        Assert.Contains(App.UI.Localization.ResourceLocalizationService.Shared.GetString("StatusLoading"), model.SelectedSyncStatus);
        model.UpdateSyncStatus(1, "error", App.Core.Providers.ProviderErrorKind.Authentication, "account:1");
        var first = model.SelectedSyncStatus;
        Assert.Contains(App.UI.Localization.ResourceLocalizationService.Shared.GetString("SyncErrorAuthentication"), first);
        Assert.DoesNotContain("example.test", first);
        model.SelectedAccount = new(2, "Second", "imap", "second@example.test");
        Assert.DoesNotContain(App.UI.Localization.ResourceLocalizationService.Shared.GetString("SyncErrorAuthentication"), model.SelectedSyncStatus);
        model.UpdateSyncStatus(2, "error", App.Core.Providers.ProviderErrorKind.Network);
        Assert.Contains(App.UI.Localization.ResourceLocalizationService.Shared.GetString("SyncErrorNetwork"), model.SelectedSyncStatus);
        model.SelectedAccount = new(1, "First", "imap", "first@example.test"); Assert.Equal(first, model.SelectedSyncStatus);
    }
    [Fact]
    public async Task DiscoveryRequiresReviewAndExplicitSaveAndClearsSecret()
    {
        var service = new Service(); var scope = new ActiveAccountScope(); var vm = new AccountSetupViewModel(new Discovery(), service, scope) { Email = "a@example.test" };
        await vm.DiscoverAsync(); Assert.True(vm.IsReviewing); Assert.Equal(0, service.Saves); Assert.Null(scope.AccountId);
        vm.Secret = "secret"; await vm.TestAsync(); Assert.Equal(1, service.Tests); Assert.Equal(0, service.Saves);
        await vm.SaveAsync(); Assert.Equal(1, service.Saves); Assert.Equal(7, scope.AccountId); Assert.Empty(vm.Secret);
    }
    [Fact]
    public async Task ManualSetupDoesNotDiscoverAndFailedSavePreservesForm()
    {
        var service = new Service { Fail = true }; var discovery = new Discovery(); var vm = new AccountSetupViewModel(discovery, service, new ActiveAccountScope()) { Email = "a@example.test" };
        vm.Manual(); vm.Host = "imap.example.test"; vm.Secret = "password"; await vm.SaveAsync();
        Assert.Equal(0, discovery.Calls); Assert.Equal("imap.example.test", vm.Host); Assert.True(vm.IsReviewing); Assert.Contains("failed", vm.Status, StringComparison.OrdinalIgnoreCase);
        vm.Cancel(); Assert.Empty(vm.Secret);
    }
    [Fact]
    public async Task ActualSetupViewHasAccessibleFieldsAndExecutableCommands()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(async () =>
        {
            var commands = new App.UI.Commands.CommandRegistry();
            foreach (var id in new[] { "discover", "manual", "test", "save", "cancel", "select", "policy", "folderpolicy", "signin", "reconnect" }) commands.Register(new("account." + id, "AccountTitle", "account"));
            var vm = new AccountSetupViewModel(new Discovery(), new Service(), new ActiveAccountScope()) { Email = "a@example.test" };
            var view = new AccountSetupView(vm, commands); var window = new Window { Content = view }; window.Show();
            await commands.ExecuteAsync("account.manual");
            Assert.True(vm.IsReviewing); Assert.All(view.GetLogicalDescendants().OfType<TextBox>(), box => Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(box))));
            window.Close(); return true;
        }, CancellationToken.None);
    }
    private sealed class Discovery : IAccountDiscovery
    {
        public int Calls;
        public Task<AccountDiscoveryResult> DiscoverAsync(string email, CancellationToken token = default) { Calls++; return Task.FromResult(new AccountDiscoveryResult([new(new("imap.example.test", UserName: email, AuthenticationType: "password", SmtpHost: "smtp.example.test"), "fixture")])); }
    }
    private sealed class Service : IAccountSetupService
    {
        public int Saves, Tests; public bool Fail;
        public Task<IReadOnlyList<AccountSummary>> ListAsync(CancellationToken token = default) => Task.FromResult<IReadOnlyList<AccountSummary>>([]);
        public Task TestAsync(ImapAccountConfig config, string secret, CancellationToken token = default) { Tests++; return Task.CompletedTask; }
        public Task<long> SaveAsync(string name, string email, ImapAccountConfig config, string secret, AccountSyncPolicy policy, CancellationToken token = default) { if (Fail) throw new IOException(); Saves++; return Task.FromResult(7L); }
    }
}
