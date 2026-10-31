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
    public async Task ComposeActionsRemainInViewWhenTheEditorNeedsScrolling()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(() =>
        {
            var compose = new ComposeView();
            var window = new Window { Content = compose, Width = 800, Height = 600 }; window.Show(); Dispatcher.UIThread.RunJobs();
            var footer = compose.GetVisualDescendants().OfType<WrapPanel>().Single(p => p.Classes.Contains("compose-actions"));
            var position = footer.TranslatePoint(default, window);
            Assert.NotNull(position); Assert.True(position.Value.Y > 0);
            Assert.True(position.Value.Y + footer.Bounds.Height <= window.Bounds.Height);
            Assert.DoesNotContain(footer.GetVisualAncestors(), ancestor => ancestor is ScrollViewer);
            window.Close(); return Task.FromResult(true);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task MissingHtmlPolicyKeepsPlainTextAndNeverCreatesANativeHost()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(() =>
        {
            var view = new MessageHtmlView { DocumentPolicy = null, PlainText = "readable fallback", Html = "<iframe src='http://127.0.0.1/untrusted'></iframe>" };
            var window = new Window { Content = view, Width = 1024, Height = 768 }; window.Show(); Dispatcher.UIThread.RunJobs();
            Assert.True(view.FindControl<ScrollViewer>("PlainHost")!.IsEffectivelyVisible);
            Assert.Equal("readable fallback", view.FindControl<TextBlock>("ContentText")!.Text);
            Assert.Empty(view.GetVisualDescendants().OfType<NativeWebView>());
            window.Close(); return Task.FromResult(true);
        }, CancellationToken.None);
    }
    [Fact]
    public async Task MailDividersResizeWithKeyboardAndRetainWidthsAcrossCompactLayouts()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(() =>
        {
            var view = new MailPlaceholderView();
            var window = new Window { Width = 1280, Height = 768, Content = view };
            window.Show(); Dispatcher.UIThread.RunJobs();
            var columns = view.FindControl<Grid>("MailPanes")!.ColumnDefinitions;
            var mailbox = view.FindControl<GridSplitter>("MailboxSplitter")!;
            var header = view.FindControl<GridSplitter>("HeaderSplitter")!;
            Assert.True(mailbox.IsEffectivelyVisible); Assert.True(header.IsEffectivelyVisible);
            var original = columns[0].ActualWidth;
            view.FocusMailboxDivider();
            window.KeyPress(Avalonia.Input.Key.Right, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.ArrowRight, null);
            window.KeyRelease(Avalonia.Input.Key.Right, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.ArrowRight, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(columns[0].ActualWidth > original);
            var resized = columns[0].ActualWidth;
            original = columns[2].ActualWidth;
            view.FocusHeaderDivider();
            window.KeyPress(Avalonia.Input.Key.Right, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.ArrowRight, null);
            window.KeyRelease(Avalonia.Input.Key.Right, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.ArrowRight, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(columns[2].ActualWidth > original);
            var point = header.TranslatePoint(new Point(3, 40), window)!.Value;
            original = columns[2].ActualWidth;
            window.MouseMove(point, Avalonia.Input.RawInputModifiers.None);
            window.MouseDown(point, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.None);
            window.MouseMove(point + new Vector(40, 0), Avalonia.Input.RawInputModifiers.LeftMouseButton);
            window.MouseUp(point + new Vector(40, 0), Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs(); Assert.True(columns[2].ActualWidth > original);
            Assert.True(columns[4].ActualWidth >= 240);
            window.Width = 640; Dispatcher.UIThread.RunJobs();
            Assert.False(mailbox.IsEffectivelyVisible); Assert.False(header.IsEffectivelyVisible);
            window.Width = 1280; Dispatcher.UIThread.RunJobs();
            Assert.Equal(resized, columns[0].ActualWidth);
            view.ResetPaneWidths(); Dispatcher.UIThread.RunJobs();
            Assert.Equal(220, columns[0].ActualWidth); Assert.Equal(360, columns[2].ActualWidth);
            window.Close(); return Task.FromResult(true);
        }, CancellationToken.None);
    }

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
                    var preferences = host.Services.GetRequiredService<global::App.Core.Storage.IAppPreferences>();
                    window.Width = 1024; window.Height = 768; Dispatcher.UIThread.RunJobs();
                    var activeView = shell.ActiveView;
                    await shell.Commands.ExecuteAsync("theme.dark"); Dispatcher.UIThread.RunJobs();
                    Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, Application.Current!.RequestedThemeVariant);
                    Assert.Equal("dark", await preferences.GetThemeAsync());
                    Assert.True(view.FindControl<ToggleSwitch>("AppearanceSwitch")!.IsChecked);
                    Assert.Same(activeView, shell.ActiveView);
                    var darkBackground = window.Background;
                    await shell.Commands.ExecuteAsync("theme.light"); Dispatcher.UIThread.RunJobs();
                    Assert.Equal(Avalonia.Styling.ThemeVariant.Light, Application.Current.RequestedThemeVariant);
                    Assert.NotEqual(darkBackground, window.Background);
                    Assert.False(view.FindControl<ToggleSwitch>("AppearanceSwitch")!.IsChecked);
                    Assert.Single(view.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("current"));
                    Assert.All(view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("nav")), b =>
                    {
                        var origin = b.TranslatePoint(default, window);
                        Assert.NotNull(origin); Assert.True(origin.Value.X >= 0 && origin.Value.X + b.Bounds.Width <= window.Bounds.Width + 1);
                    });
                    await shell.Commands.ExecuteAsync("theme.system"); Dispatcher.UIThread.RunJobs();
                    Assert.Equal(Avalonia.Styling.ThemeVariant.Default, Application.Current.RequestedThemeVariant);
                    var content = view.GetVisualDescendants().OfType<ContentControl>().First(c => c.Content is MailPlaceholderView);
                    Assert.True(shell.Commands.CanExecute("att.view.grid"));
                    await shell.Commands.ExecuteAsync("att.view.grid"); Dispatcher.UIThread.RunJobs();
                    Assert.IsType<AttachmentsPlaceholderView>(shell.SecondaryView);
                    Assert.Same(activeView, content.Content); Assert.False(content.IsVisible);
                    var attachments = (AttachmentsPlaceholderView)shell.SecondaryView!;
                    var splitter = attachments.FindControl<GridSplitter>("FilterSplitter")!;
                    var grid = (Grid)splitter.Parent!;
                    var before = grid.ColumnDefinitions[0].ActualWidth;
                    await shell.Commands.ExecuteAsync("att.layout.filters");
                    window.KeyPress(Avalonia.Input.Key.Right, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.ArrowRight, null);
                    window.KeyRelease(Avalonia.Input.Key.Right, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.ArrowRight, null);
                    Dispatcher.UIThread.RunJobs();
                    Assert.True(grid.ColumnDefinitions[0].ActualWidth > before);
                    Assert.True(grid.ColumnDefinitions[2].ActualWidth >= 240);
                    await shell.Commands.ExecuteAsync("nav.attachments"); Dispatcher.UIThread.RunJobs();
                    Assert.IsType<AttachmentsPlaceholderView>(shell.SecondaryView);
                    Assert.Same(activeView, content.Content); Assert.False(content.IsVisible);
                    await shell.Commands.ExecuteAsync("storage.integrity"); Dispatcher.UIThread.RunJobs();
                    Assert.IsType<global::App.UI.Storage.StorageView>(shell.SecondaryView);
                    Assert.Same(activeView, content.Content);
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
                    Assert.Equal(5, ((MailPlaceholderView)content.Content!).FindControl<Grid>("MailPanes")!.ColumnDefinitions.Count);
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
            Resources["MailHtmlDocumentPolicy"] = new App.Mail.Rendering.SafeMessageRenderer();
        }
    }
}
