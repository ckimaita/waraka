using App.Data.Sqlite;
using App.UI.Localization;
using App.UI.Shell;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace App.Desktop;

public sealed class App : Application
{
    private bool stopped;
    private readonly IHost? host;
    public App() { }
    public App(IHost host) => this.host = host;
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        if (host is not null) Resources["MailHtmlDocumentPolicy"] = host.Services.GetRequiredService<global::App.Mail.Rendering.SafeMessageRenderer>();
    }

    public override async void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (host is null || ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        Program.RecordStartup("FrameworkInitialized");
        var localization = host.Services.GetRequiredService<ILocalizationService>();
        var loading = new Window
        {
            Title = localization.GetString("AppName"),
            Width = 640,
            Height = 480,
            Content = new TextBlock { Text = localization.GetString("StatusLoading"), Margin = new Thickness(24) }
        };
        desktop.MainWindow = loading;
        desktop.ShutdownRequested += async (_, args) =>
        {
            if (stopped) return;
            args.Cancel = true;
            foreach (var compose in desktop.Windows.Select(w => w.Content).OfType<global::App.UI.Compose.ComposeView>())
                if (compose.DataContext is global::App.UI.Compose.ComposeViewModel vm && !await vm.PrepareCloseAsync()) return;
            try { using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15)); await host.StopAsync(timeout.Token); }
            catch (OperationCanceledException) { }
            finally
            {
                try { await host.Services.GetRequiredService<global::App.Core.Mail.IAttachmentHandoff>().CleanupAsync(); }
                finally { stopped = true; desktop.Shutdown(); }
            }
        };
        try
        {
            await Task.Run(async () =>
            {
                try { await host.Services.GetRequiredService<global::App.Core.Mail.IAttachmentTemporaryStore>().RecoverAsync(); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { /* Cleanup is best effort; checked Open still fails closed if its private store is unavailable. */ }
                await host.Services.GetRequiredService<SqliteDatabase>().InitializeAsync();
                Program.RecordStartup("StorageReady");
                await host.Services.GetRequiredService<global::App.Data.Repositories.OutboxRepository>().RecoverInterruptedAsync();
                try { await global::App.Platform.Security.LegacySecretMigration.MigrateAsync(host.Services.GetRequiredService<global::App.Platform.Paths.IAppPaths>(), host.Services.GetRequiredService<global::App.Core.Security.ISecretStore>()); }
                catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or UnauthorizedAccessException or IOException or PlatformNotSupportedException) { /* Cached mail remains usable; authentication is surfaced by sync. */ }
                var culture = await host.Services.GetRequiredService<global::App.Core.Storage.IAppPreferences>().GetCultureAsync();
                if (culture is not null)
                {
                    try { ResourceLocalizationService.Shared.SetCulture(System.Globalization.CultureInfo.GetCultureInfo(culture)); }
                    catch (System.Globalization.CultureNotFoundException) { }
                }
                var accounts = await host.Services.GetRequiredService<global::App.Data.Repositories.AccountRepository>().ListAsync();
                var selected = await host.Services.GetRequiredService<global::App.Core.Storage.IAppPreferences>().GetActiveAccountAsync();
                var first = accounts.FirstOrDefault(a => a.Id == selected && a.Kind == global::App.Core.Accounts.AccountKinds.Imap) ?? accounts.FirstOrDefault(a => a.Kind == global::App.Core.Accounts.AccountKinds.Imap);
                if (first is not null) host.Services.GetRequiredService<global::App.Core.Accounts.IActiveAccountScope>().Select(first.Id);
                await host.Services.GetRequiredService<global::App.UI.Commands.KeymapRuntime>().LoadAsync();
                await host.StartAsync();
                Program.RecordStartup("HostStarted");
            });
            if (stopped) return;
            global::App.UI.Styles.ThemePreference.Apply(await host.Services.GetRequiredService<global::App.Core.Storage.IAppPreferences>().GetThemeAsync());
            if (host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["reader-lifecycle"] == "true")
            {
                var lifecycleReport = host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["renderer-report"] ?? throw new ArgumentException("Lifecycle probe report required.");
                var probe = NativeReaderLifecycleProbe.Create(host.Services.GetRequiredService<global::App.Mail.Rendering.SafeMessageRenderer>(), lifecycleReport);
                desktop.MainWindow = probe; probe.Show(); loading.Close(); return;
            }
            if (host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["print-probe"] == "true")
            {
                var printReport = host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["renderer-report"] ?? throw new ArgumentException("Print probe report required.");
                var probe = NativePrintProbe.Create(host.Services.GetRequiredService<global::App.Mail.Rendering.SafeMessageRenderer>(), printReport);
                desktop.MainWindow = probe; probe.Show(); loading.Close(); return;
            }
            if (host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["reader-usability"] == "true")
            {
                var readerReport = host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["renderer-report"] ?? throw new ArgumentException("Reader probe report required.");
                var probe = await NativeReaderUsabilityProbe.CreateAsync(host.Services.GetRequiredService<global::App.Mail.Rendering.SafeMessageRenderer>(), readerReport);
                desktop.MainWindow = probe; probe.Show(); loading.Close(); return;
            }
            if (host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["renderer-security"] == "true")
            {
                var securityReport = host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["renderer-report"] ?? throw new ArgumentException("Security probe report path required.");
                var securityProbe = await NativeSecurityProbe.CreateAsync(host.Services.GetRequiredService<global::App.Mail.Rendering.SafeMessageRenderer>(), securityReport);
                desktop.MainWindow = securityProbe; securityProbe.Show(); loading.Close(); return;
            }
            if (host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["renderer-smoke"] == "true")
            {
                var probe = NativeRenderingProbe.Create(host.Services.GetRequiredService<global::App.Mail.Rendering.SafeMessageRenderer>(), host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["renderer-report"]);
                desktop.MainWindow = probe; probe.Show(); loading.Close(); return;
            }
            var window = host.Services.GetRequiredService<MainWindow>();
            Program.RecordStartup("WindowConstructed");
            desktop.MainWindow = window;
            window.Show();
            Program.RecordStartup("WindowShown");
            if (host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["performance-report"] is { } report)
                DesktopPerformanceProbe.Start(window, host.Services.GetRequiredService<ShellViewModel>(), report, Program.StartupClock, host.Services.GetRequiredService<global::App.Data.Sqlite.SqliteWriteQueue>(), host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["performance-scroll"] == "true");
            if (host.Services.GetRequiredService<global::App.Core.Accounts.IActiveAccountScope>().AccountId is null)
                host.Services.GetRequiredService<ShellViewModel>().Navigate(ShellDestination.Settings);
            loading.Close();
        }
        catch
        {
            loading.Content = new TextBlock { Text = localization.GetString("StartupFailed"), Margin = new Thickness(24) };
        }
    }
}
