using Avalonia;
using Avalonia.Controls;

namespace App.UI.Mail;

public partial class MessageHtmlView : UserControl
{
    public static readonly StyledProperty<global::App.Core.Mail.IHtmlDocumentPolicy?> DocumentPolicyProperty =
        AvaloniaProperty.Register<MessageHtmlView, global::App.Core.Mail.IHtmlDocumentPolicy?>(nameof(DocumentPolicy));
    public global::App.Core.Mail.IHtmlDocumentPolicy? DocumentPolicy { get => GetValue(DocumentPolicyProperty); set => SetValue(DocumentPolicyProperty, value); }
    private int navigationVersion;
    private string? derivedPlainText;
    public static readonly StyledProperty<string?> HtmlProperty =
        AvaloniaProperty.Register<MessageHtmlView, string?>(nameof(Html));
    public static readonly StyledProperty<string?> PlainTextProperty = AvaloniaProperty.Register<MessageHtmlView, string?>(nameof(PlainText));
    public static readonly StyledProperty<bool> ForcePlainTextProperty = AvaloniaProperty.Register<MessageHtmlView, bool>(nameof(ForcePlainText));
    public bool ForcePlainText { get => GetValue(ForcePlainTextProperty); set => SetValue(ForcePlainTextProperty, value); }
    public string? PlainText { get => GetValue(PlainTextProperty); set => SetValue(PlainTextProperty, value); }
    public static readonly StyledProperty<bool> AllowRemoteContentProperty =
        AvaloniaProperty.Register<MessageHtmlView, bool>(nameof(AllowRemoteContent));

    public string? Html
    {
        get => GetValue(HtmlProperty);
        set => SetValue(HtmlProperty, value);
    }

    public bool AllowRemoteContent
    {
        get => GetValue(AllowRemoteContentProperty);
        set => SetValue(AllowRemoteContentProperty, value);
    }

    private NativeWebView? webView;
    public event Action<bool>? RenderingCompleted;
    public event Action<string>? ProbeDiagnostic;
    private bool loadingDocument;
    private readonly Avalonia.Threading.DispatcherTimer timeout = new() { Interval = TimeSpan.FromSeconds(12) };

    public MessageHtmlView()
    {
        InitializeComponent();
        timeout.Tick += (_, _) => { timeout.Stop(); SetCurrentValue(ForcePlainTextProperty, true); RenderingCompleted?.Invoke(false); };
        AttachedToVisualTree += (_, _) => Navigate(Html);
        DetachedFromVisualTree += (_, _) => { navigationVersion++; timeout.Stop(); if (webView is not null) RenderHost.Children.Remove(webView); webView = null; PlainHost.IsVisible = true; };
        PropertyChanged += (_, args) =>
        {
            if (args.Property == HtmlProperty) derivedPlainText = null;
            if (args.Property == PlainTextProperty && !string.IsNullOrWhiteSpace(Html))
            {
                ContentText.Text = PlainText ?? derivedPlainText ?? Localization.ResourceLocalizationService.Shared.GetString("NoMessageContent"); return;
            }
            if (args.Property == HtmlProperty || args.Property == PlainTextProperty || args.Property == AllowRemoteContentProperty || args.Property == ForcePlainTextProperty || args.Property == DocumentPolicyProperty)
            {
                Navigate(Html);
            }
        };
    }

    private void InitializeWebView()
    {
        if (webView is not null) return;
        try
        {
            webView = new NativeWebView();
            webView.EnvironmentRequested += (_, args) =>
            {
                args.EnableDevTools = false;
                if (args is Avalonia.Platform.WindowsWebView2EnvironmentRequestedEventArgs windows)
                {
                    windows.IsInPrivateModeEnabled = true;
                    windows.AllowSingleSignOnUsingOSPrimaryAccount = false;
                    windows.AdditionalBrowserArguments = "--disable-background-networking --disable-component-update --disable-sync --no-first-run";
                }
                if (args is Avalonia.Platform.AppleWKWebViewEnvironmentRequestedEventArgs apple) apple.NonPersistentDataStore = true;
                if (args is Avalonia.Platform.GtkWebViewEnvironmentRequestedEventArgs gtk) { gtk.EphemeralDataManager = true; gtk.DisableCache = true; }
            };
            webView.NavigationStarted += async (_, args) =>
            {
                var hosted = global::App.Core.Mail.MessageNavigationPolicy.IsHostedDocument(args.Request, loadingDocument);
                ProbeDiagnostic?.Invoke("Navigation scheme: " + (args.Request?.Scheme ?? "none") + "; pending=" + loadingDocument + "; hosted=" + hosted);
                if (hosted) { args.Cancel = false; return; }
                args.Cancel = true;
                await ConfirmLinkAsync(args.Request);
            };
            webView.NewWindowRequested += async (_, args) => { args.Handled = true; await ConfirmLinkAsync(args.Request); };
            // NativeWebView replays its cached NavigateToString when the adapter is created.
            // Navigating again here cancels that load and reports a misleading failure.
            webView.NavigationCompleted += (_, args) =>
            {
                ProbeDiagnostic?.Invoke(args.IsSuccess ? "Navigation succeeded" : "Navigation failed");
                // A replaced navigation also completes unsuccessfully. Let the bounded watchdog
                // handle a persistent failure instead of aborting a newer in-flight document.
                if (!args.IsSuccess) return;
                timeout.Stop();
                loadingDocument = false;
                PlainHost.IsVisible = ForcePlainText;
                RenderingCompleted?.Invoke(true);
            };
            RenderHost.Children.Add(webView);

        }
        catch { if (webView is not null) RenderHost.Children.Remove(webView); webView = null; PlainHost.IsVisible = true; }
    }

    private async void Navigate(string? html)
    {
        var version = ++navigationVersion;
        ContentText.Text = PlainText ?? derivedPlainText ?? Localization.ResourceLocalizationService.Shared.GetString("NoMessageContent");
        if (ForcePlainText || string.IsNullOrWhiteSpace(html))
        {
            timeout.Stop();
            if (webView is not null) RenderHost.Children.Remove(webView);
            webView = null; PlainHost.IsVisible = true; return;
        }
        var policy = DocumentPolicy;
        var allowRemote = AllowRemoteContent;
        string? guarded;
        try { guarded = policy is null ? null : await Task.Run(() => policy.Sanitize(html, allowRemote)); }
        catch { guarded = null; }
        if (version != navigationVersion) return;
        if (guarded is null)
        {
            timeout.Stop();
            if (webView is not null) RenderHost.Children.Remove(webView);
            webView = null; PlainHost.IsVisible = true; RenderingCompleted?.Invoke(false); return;
        }
        if (PlainText is null)
        {
            var text = await Task.Run(() => StripMarkup(guarded));
            if (version != navigationVersion) return;
            derivedPlainText = text; ContentText.Text = text;
        }
        if (webView is null && TopLevel.GetTopLevel(this) is not null) InitializeWebView();
        if (webView is null) return;
        webView.IsVisible = true;
        try
        {
            // Guard first: CSP alone cannot prevent every engine's speculative connection.
            var csp = "default-src 'none'; script-src 'none'; object-src 'none'; frame-src 'none'; connect-src 'none'; form-action 'none'; base-uri 'none'; style-src 'none'; img-src " + (allowRemote ? "data: https: http:" : "data:") + ";";
            var document = "<!doctype html><meta http-equiv=\"Content-Security-Policy\" content=\"" + csp + "\"><meta name=\"referrer\" content=\"no-referrer\">" + guarded;
            loadingDocument = true;
            timeout.Stop(); timeout.Start();
            webView.NavigateToString(document, new Uri("about:blank"));
            PlainHost.IsVisible = false;
        }
        catch { PlainHost.IsVisible = true; }
    }

    private async Task ConfirmLinkAsync(Uri? target)
    {
        if (target is null || !target.IsAbsoluteUri || target.Scheme is not ("http" or "https" or "mailto") || TopLevel.GetTopLevel(this) is not Window owner) return;
        var strings = Localization.ResourceLocalizationService.Shared;
        var dialog = new Window { Title = strings.GetString("OpenExternalLink"), FlowDirection = owner.FlowDirection, Width = 560, Height = 220 };
        var open = new Button { Content = strings.GetString("OpenExternalLink") };
        var cancel = new Button { Content = strings.GetString("Close") };
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = target.AbsoluteUri, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        panel.Children.Add(open); panel.Children.Add(cancel); dialog.Content = panel;
        open.Click += async (_, _) => { dialog.Close(); await owner.Launcher.LaunchUriAsync(target); };
        cancel.Click += (_, _) => dialog.Close();
        await dialog.ShowDialog(owner);
    }

    private static string StripMarkup(string html)
    {
        try
        {
            var text = System.Text.RegularExpressions.Regex.Replace(html, "<[^>]+>", " ", System.Text.RegularExpressions.RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));
            return System.Net.WebUtility.HtmlDecode(text).Trim();
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return Localization.ResourceLocalizationService.Shared.GetString("NoMessageContent");
        }
    }
}
