using App.Core.Mail;
using App.UI.Localization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace App.UI.Mail;

public sealed class MessagePrintWindow : Window
{
    private NativeWebView? browser;
    internal event Action<NativeWebView>? HostReady;
    private readonly DispatcherTimer timeout = new() { Interval = TimeSpan.FromSeconds(12) };

    public MessagePrintWindow(MessagePrintDocument document) : this(document, () => new NativeWebView()) { }
    internal MessagePrintWindow(MessagePrintDocument document, Func<NativeWebView?> factory)
    {
        var strings = ResourceLocalizationService.Shared;
        Title = strings.GetString("PrintEmail"); Width = 820; Height = 700;
        var print = new Button { Content = strings.GetString("PrintEmail"), IsEnabled = false };
        var close = new Button { Content = strings.GetString("Close"), IsCancel = true, IsDefault = true };
        AutomationProperties.SetName(print, strings.GetString("PrintEmail")); AutomationProperties.SetName(close, strings.GetString("Close"));
        var status = new TextBlock { Text = strings.GetString("PrintPreparing"), TextWrapping = TextWrapping.Wrap };
        var note = new TextBlock { Text = strings.GetString("PrintPrivacyNotice"), TextWrapping = TextWrapping.Wrap };
        var footer = new StackPanel { Spacing = 8, Margin = new Thickness(12) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 }; buttons.Children.Add(print); buttons.Children.Add(close);
        footer.Children.Add(note); footer.Children.Add(status); footer.Children.Add(buttons);
        var host = new Grid();
        var fallback = new ScrollViewer { Content = new SelectableTextBlock { Text = document.PlainText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16) } };
        host.Children.Add(fallback);
        var layout = new DockPanel(); DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer); layout.Children.Add(host); Content = layout;
        void Unavailable() { timeout.Stop(); print.IsEnabled = false; status.Text = strings.GetString("PrintUnavailable"); if (browser is not null) browser.IsVisible = false; fallback.IsVisible = true; }
        timeout.Tick += (_, _) => Unavailable();
        Opened += (_, _) =>
        {
            close.Focus();
            try
            {
                browser = factory(); if (browser is null) { Unavailable(); return; }
                browser.Background = Brushes.White;
                browser.EnvironmentRequested += (_, args) =>
                {
                    args.EnableDevTools = false;
                    if (args is Avalonia.Platform.WindowsWebView2EnvironmentRequestedEventArgs windows)
                    {
                        windows.IsInPrivateModeEnabled = true; windows.AllowSingleSignOnUsingOSPrimaryAccount = false;
                        windows.AdditionalBrowserArguments = "--disable-background-networking --disable-component-update --disable-sync --no-first-run";
                    }
                    if (args is Avalonia.Platform.AppleWKWebViewEnvironmentRequestedEventArgs apple) apple.NonPersistentDataStore = true;
                    if (args is Avalonia.Platform.GtkWebViewEnvironmentRequestedEventArgs gtk) { gtk.EphemeralDataManager = true; gtk.DisableCache = true; }
                };
                var loading = true;
                browser.NavigationStarted += (_, args) => args.Cancel = !MessageNavigationPolicy.IsHostedDocument(args.Request, loading);
                browser.NewWindowRequested += (_, args) => args.Handled = true;
                browser.NavigationCompleted += (_, args) =>
                {
                    if (!args.IsSuccess) return;
                    loading = false; timeout.Stop(); fallback.IsVisible = false; print.IsEnabled = true; status.Text = strings.GetString("PrintReady");
                    HostReady?.Invoke(browser);
                };
                browser.NavigateToString(document.Html); host.Children.Add(browser); timeout.Start();
            }
            catch { Unavailable(); }
        };
        print.Click += (_, _) =>
        {
            if (!print.IsEnabled || browser is null) return;
            try { browser.ShowPrintUI(); status.Text = strings.GetString("PrintDialogRequested"); }
            catch { Unavailable(); }
        };
        close.Click += (_, _) => Close();
        Closed += (_, _) => { timeout.Stop(); if (browser is not null) host.Children.Remove(browser); browser = null; };
    }
}
