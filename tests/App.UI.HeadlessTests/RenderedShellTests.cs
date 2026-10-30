using System.Globalization;
using App.Core.Mail;
using App.Core.Providers;
using App.Data.Repositories;
using App.Data.Sqlite;
using App.Platform.Paths;
using App.UI.Commands;
using App.UI.Compose;
using App.UI.Localization;
using App.UI.Mail;
using App.UI.Shell;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace App.UI.HeadlessTests;

public sealed class RenderedShellTests
{
    [Fact]
    public async Task RendererProbePlainTextFallbackIsVisibleAndMeasured()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(() =>
        {
            var window = global::App.Desktop.NativeRenderingProbe.Create(new global::App.Mail.Rendering.SafeMessageRenderer());
            var view = ((DockPanel)window.Content!).Children.OfType<MessageHtmlView>().Single();
            view.ForcePlainText = true;
            window.Show(); Dispatcher.UIThread.RunJobs();
            var text = view.FindControl<TextBlock>("ContentText")!;
            Assert.False(string.IsNullOrEmpty(text.Text)); Assert.True(text.IsEffectivelyVisible);
            Assert.True(text.Bounds.Height > 0, $"Text bounds: {text.Bounds}; view bounds: {view.Bounds}");
            window.Close(); return Task.FromResult(true);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task DesktopGraphStartsWithoutAccountsAndRenderedShellNavigatesAndRelocalizes()
    {
        var directory = Path.Combine(Path.GetTempPath(), "waraka-headless-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
            await session.Dispatch(async () =>
            {
                var localization = ResourceLocalizationService.Shared;
                localization.SetCulture(CultureInfo.GetCultureInfo("en-US"));
                using var host = global::App.Desktop.Program.CreateHost(new AppPaths(directory));
                await Task.Run(() => host.Services.GetRequiredService<SqliteDatabase>().InitializeAsync());
                await host.Services.GetRequiredService<KeymapRuntime>().LoadAsync();
                await host.StartAsync();
                try
                {
                    Assert.Empty(await host.Services.GetRequiredService<AccountRepository>().ListAsync());
                    Assert.IsType<global::App.Mail.UnavailableMailProvider>(await host.Services.GetRequiredService<IMailProviderFactory>().GetDefaultProviderAsync());
                    Assert.NotNull(host.Services.GetRequiredService<IReadMailService>());
                    var shell = host.Services.GetRequiredService<ShellViewModel>();
                    var window = host.Services.GetRequiredService<global::App.Desktop.MainWindow>();
                    window.Show(); Dispatcher.UIThread.RunJobs();
                    var view = window.GetVisualDescendants().OfType<ShellView>().Single();
                    var content = view.GetVisualDescendants().OfType<ContentControl>().First(c => c.Content is MailPlaceholderView);
                    Assert.True(shell.Commands.CanExecute("att.view.grid"));
                    await shell.Commands.ExecuteAsync("att.view.grid"); Dispatcher.UIThread.RunJobs();
                    Assert.IsType<AttachmentsPlaceholderView>(content.Content);
                    await shell.Commands.ExecuteAsync("nav.attachments"); Dispatcher.UIThread.RunJobs();
                    Assert.IsType<AttachmentsPlaceholderView>(content.Content);
                    await shell.Commands.ExecuteAsync("storage.integrity"); Dispatcher.UIThread.RunJobs();
                    Assert.IsType<global::App.UI.Storage.StorageView>(content.Content);
                    await shell.Commands.ExecuteAsync("nav.mail"); Dispatcher.UIThread.RunJobs();
                    Assert.IsType<MailPlaceholderView>(content.Content);
                    ComposeView? compose = null; shell.ComposeRequested += c => compose = c;
                    await shell.Commands.ExecuteAsync("compose.open");
                    Assert.IsType<ComposeViewModel>(compose?.DataContext);
                    var newMessage = view.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "New message"));
                    localization.SetCulture(CultureInfo.GetCultureInfo("ja")); Dispatcher.UIThread.RunJobs();
                    Assert.Equal("新規メール", localization.GetString("NewMessage"));
                    Assert.Equal("新規メール", newMessage.Content);
                    localization.SetCulture(CultureInfo.GetCultureInfo("ar")); Dispatcher.UIThread.RunJobs();
                    Assert.Equal(Avalonia.Media.FlowDirection.RightToLeft, view.FlowDirection);
                    localization.SetCulture(CultureInfo.GetCultureInfo("qps-ploc")); Dispatcher.UIThread.RunJobs();
                    Assert.Contains("[!!", newMessage.Content?.ToString());
                    Assert.Equal(1024, window.MinWidth); Assert.Equal(768, window.MinHeight);
                    window.Width = 1024; window.Height = 768; Dispatcher.UIThread.RunJobs();
                    Assert.Equal(3, ((MailPlaceholderView)content.Content!).FindControl<Grid>("MailPanes")!.ColumnDefinitions.Count);
                    window.MinWidth = 0; window.Width = 640; Dispatcher.UIThread.RunJobs();
                    var mail = (MailPlaceholderView)content.Content!;
                    Assert.Equal(0, mail.FindControl<Grid>("MailPanes")!.ColumnDefinitions[0].Width.Value);
                    var plain = new MessageHtmlView { PlainText = "plain-only body" };
                    Assert.Equal("plain-only body", plain.FindControl<TextBlock>("ContentText")!.Text);
                    window.Close();
                }
                finally { localization.SetCulture(CultureInfo.GetCultureInfo("en-US")); await host.StopAsync(); }
                return true;
            }, CancellationToken.None);
        }
        finally { SqliteConnection.ClearAllPools(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}

public static class HeadlessAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApplication>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    private sealed class TestApplication : Application
    {
        public override void Initialize()
        {
            RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
            Styles.Add(new App.UI.Styles.WarakaTheme());
            Resources.MergedDictionaries.Add(new App.UI.Styles.ThemeTokens());
        }
    }
}
