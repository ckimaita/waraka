using App.UI.Commands;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace App.UI.Accounts;

public partial class AccountSetupView : UserControl
{
    private readonly CommandRegistry? commands;
    public AccountSetupView() => InitializeComponent();
    public AccountSetupView(AccountSetupViewModel model, CommandRegistry commands) : this()
    {
        this.commands = commands; DataContext = model;
        commands.Bind("account.discover", model.DiscoverAsync); commands.Bind("account.test", model.TestAsync); commands.Bind("account.save", model.SaveAsync);
        commands.Bind("account.manual", () => { model.Manual(); return Task.CompletedTask; });
        commands.Bind("account.cancel", () => { model.Cancel(); return Task.CompletedTask; }); commands.Bind("account.select", model.SelectAsync);
        commands.Bind("account.policy", () => model.SavePolicyAsync(false)); commands.Bind("account.folderpolicy", () => model.SavePolicyAsync(true));
        commands.Bind("account.signin", () => model.SignInAsync(LaunchBrowserAsync)); commands.Bind("account.reconnect", () => model.ReconnectAsync(LaunchBrowserAsync));
        AttachedToVisualTree += async (_, _) => { try { await model.LoadAsync(); } catch { } };
        EventHandler culture = (_, _) => model.RefreshCulture();
        AttachedToVisualTree += (_, _) => Localization.ResourceLocalizationService.Shared.CultureChanged += culture;
        DetachedFromVisualTree += (_, _) => { model.Cancel(); Localization.ResourceLocalizationService.Shared.CultureChanged -= culture; };
    }
    private Task Execute(string command) => commands?.ExecuteAsync(command) ?? Task.CompletedTask;
    private async void OnSelect(object? s, RoutedEventArgs e) => await Execute("account.select");
    private async void OnDiscover(object? s, RoutedEventArgs e) => await Execute("account.discover");
    private async void OnManual(object? s, RoutedEventArgs e) => await Execute("account.manual");
    private async void OnTest(object? s, RoutedEventArgs e) => await Execute("account.test");
    private async void OnSave(object? s, RoutedEventArgs e) => await Execute("account.save");
    private async void OnCancel(object? s, RoutedEventArgs e) => await Execute("account.cancel");
    private async void OnPolicy(object? s, RoutedEventArgs e) => await Execute("account.policy");
    private async void OnFolderPolicy(object? s, RoutedEventArgs e) => await Execute("account.folderpolicy");
    private async Task LaunchBrowserAsync(Uri uri)
    {
        if (TopLevel.GetTopLevel(this) is not { } owner || !await owner.Launcher.LaunchUriAsync(uri)) throw new InvalidOperationException();
    }
    private async void OnSignIn(object? s, RoutedEventArgs e) => await Execute("account.signin");
    private async void OnReconnect(object? s, RoutedEventArgs e) => await Execute("account.reconnect");
}
