using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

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

    public static readonly StyledProperty<Color> DocumentBackgroundProperty = AvaloniaProperty.Register<MessageHtmlView, Color>(nameof(DocumentBackground), Color.Parse("#FFFFFF"));
    public static readonly StyledProperty<Color> DocumentForegroundProperty = AvaloniaProperty.Register<MessageHtmlView, Color>(nameof(DocumentForeground), Color.Parse("#172033"));
    public static readonly StyledProperty<Color> DocumentLinkProperty = AvaloniaProperty.Register<MessageHtmlView, Color>(nameof(DocumentLink), Color.Parse("#4F46E5"));
    public Color DocumentBackground { get => GetValue(DocumentBackgroundProperty); set => SetValue(DocumentBackgroundProperty, value); }
    public Color DocumentForeground { get => GetValue(DocumentForegroundProperty); set => SetValue(DocumentForegroundProperty, value); }
    public Color DocumentLink { get => GetValue(DocumentLinkProperty); set => SetValue(DocumentLinkProperty, value); }

    private IReadOnlyDictionary<string, Uri> documentLinks = new Dictionary<string, Uri>();
    private NativeWebView? webView;
    public event Action<bool>? RenderingCompleted;
    public event Action<string>? ProbeDiagnostic;
    private bool loadingDocument;
    private readonly Avalonia.Threading.DispatcherTimer timeout = new() { Interval = TimeSpan.FromSeconds(12) };

    public MessageHtmlView()
    {
        InitializeComponent();
        timeout.Tick += (_, _) => { timeout.Stop(); if (webView is not null) webView.IsVisible = false; PlainHost.IsVisible = true; RenderingCompleted?.Invoke(false); };
        AttachedToVisualTree += (_, _) => Navigate(Html);
        DetachedFromVisualTree += (_, _) => { navigationVersion++; timeout.Stop(); if (webView is not null) RenderHost.Children.Remove(webView); webView = null; PlainHost.IsVisible = true; };
        PropertyChanged += (_, args) =>
        {
            if (args.Property == HtmlProperty) derivedPlainText = null;
            if (args.Property == PlainTextProperty && !string.IsNullOrWhiteSpace(Html))
            {
                SetPlainText(PlainText ?? derivedPlainText ?? Localization.ResourceLocalizationService.Shared.GetString("NoMessageContent")); return;
            }
            if (args.Property == HtmlProperty || args.Property == PlainTextProperty || args.Property == AllowRemoteContentProperty || args.Property == ForcePlainTextProperty || args.Property == DocumentPolicyProperty || args.Property == DocumentBackgroundProperty || args.Property == DocumentForegroundProperty || args.Property == DocumentLinkProperty)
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
            webView = new NativeWebView { Background = new SolidColorBrush(DocumentBackground) };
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
            webView.NavigationStarted += (_, args) =>
            {
                var target = args.Request is { } request && documentLinks.TryGetValue(request.OriginalString, out var link) ? link : null;
                var hosted = target is null && global::App.Core.Mail.MessageNavigationPolicy.IsHostedDocument(args.Request, loadingDocument);
                ProbeDiagnostic?.Invoke("Navigation scheme: " + (args.Request?.Scheme ?? "none") + "; pending=" + loadingDocument + "; hosted=" + hosted);
                if (hosted) { args.Cancel = false; return; }
                args.Cancel = true;
                // Return to the native callback before opening a dialog: showing a window
                // can pump native events before the adapter copies Cancel to WebView2.
                if (target is not null) Avalonia.Threading.Dispatcher.UIThread.Post(async () => await RequestLinkAsync(target));
            };
            webView.NewWindowRequested += (_, args) => { args.Handled = true; if (args.Request is { } request && documentLinks.TryGetValue(request.OriginalString, out var target)) Avalonia.Threading.Dispatcher.UIThread.Post(async () => await RequestLinkAsync(target)); };
            // NativeWebView replays its cached NavigateToString when the adapter is created.
            // Navigating again here cancels that load and reports a misleading failure.
            webView.NavigationCompleted += (sender, args) =>
            {
                if (!ReferenceEquals(webView, sender)) return;
                ProbeDiagnostic?.Invoke(args.IsSuccess ? "Navigation succeeded" : "Navigation failed");
                // A replaced navigation also completes unsuccessfully. Let the bounded watchdog
                // handle a persistent failure instead of aborting a newer in-flight document.
                if (!args.IsSuccess) return;
                timeout.Stop();
                loadingDocument = false;
                if (ForcePlainText || string.IsNullOrWhiteSpace(Html)) return;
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
        SetPlainText(PlainText ?? derivedPlainText ?? Localization.ResourceLocalizationService.Shared.GetString("NoMessageContent"));
        // Binding changes while another destination is active must not start a native adapter.
        if (TopLevel.GetTopLevel(this) is null) return;
        if (ForcePlainText || string.IsNullOrWhiteSpace(html))
        {
            timeout.Stop();
            if (webView is not null) webView.IsVisible = false;
            PlainHost.IsVisible = true; return;
        }
        var policy = DocumentPolicy;
        var allowRemote = AllowRemoteContent;
        global::App.Core.Mail.GuardedHtmlDocument? prepared;
        try { prepared = policy is null ? null : await Task.Run(() => policy.Prepare(html, allowRemote)); }
        catch { prepared = null; }
        if (version != navigationVersion) return;
        if (prepared is null)
        {
            timeout.Stop();
            if (webView is not null) webView.IsVisible = false;
            PlainHost.IsVisible = true; RenderingCompleted?.Invoke(false); return;
        }
        if (PlainText is null)
        {
            var text = await Task.Run(() => StripMarkup(prepared.Html));
            if (version != navigationVersion) return;
            derivedPlainText = text; SetPlainText(text);
        }
        documentLinks = prepared.Links;
        if (webView is null && TopLevel.GetTopLevel(this) is not null) InitializeWebView();
        if (webView is null) return;
        webView.IsVisible = true;
        try
        {
            // Guard first: CSP alone cannot prevent every engine's speculative connection.
            var csp = "default-src 'none'; script-src 'none'; object-src 'none'; frame-src 'none'; connect-src 'none'; form-action 'none'; base-uri 'none'; style-src 'none'; img-src " + (allowRemote ? "data: https: http:" : "data:") + ";";
            // Presentational attributes are trusted host markup; message CSS remains prohibited.
            var scheme = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? "dark" : "light";
            static string Rgb(Color color) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}");
            webView.Background = new SolidColorBrush(DocumentBackground);
            var document = "<!doctype html><html><head><meta charset=\"utf-8\"><meta http-equiv=\"Content-Security-Policy\" content=\"" + csp + "\"><meta name=\"referrer\" content=\"no-referrer\"><meta name=\"color-scheme\" content=\"" + scheme + "\"></head><body bgcolor=\"" + Rgb(DocumentBackground) + "\" text=\"" + Rgb(DocumentForeground) + "\" link=\"" + Rgb(DocumentLink) + "\" vlink=\"" + Rgb(DocumentLink) + "\">" + prepared.Html + "</body></html>";
            loadingDocument = true;
            timeout.Stop(); timeout.Start();
            webView.NavigateToString(document, new Uri("about:blank"));
            PlainHost.IsVisible = false;
        }
        catch { PlainHost.IsVisible = true; }
    }

    private int plainLinksVersion;
    private Uri? pendingLink;
    private async void SetPlainText(string text)
    {
        ContentText.Text = text; PlainLinks.ItemsSource = Array.Empty<Uri>();
        var version = ++plainLinksVersion;
        var links = await Task.Run(() => Presentation.PlainTextLinks.Find(text));
        if (version == plainLinksVersion) PlainLinks.ItemsSource = links;
    }
    private async void OnPlainLink(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Control { DataContext: Uri target }) await RequestLinkAsync(target);
    }
    private async Task RequestLinkAsync(Uri target)
    {
        pendingLink = target;
        if (this.FindAncestorOfType<Shell.ShellView>()?.DataContext is Shell.ShellViewModel shell)
            await shell.Commands.ExecuteAsync("mail.link.open");
        else await OpenPendingLinkAsync();
    }
    public Task OpenPendingLinkAsync() => ConfirmLinkAsync(pendingLink);

    private async Task ConfirmLinkAsync(Uri? target)
    {
        if (!IsEffectivelyVisible || target is null || !target.IsAbsoluteUri || target.Scheme is not ("http" or "https" or "mailto") || TopLevel.GetTopLevel(this) is not Window owner) return;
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
