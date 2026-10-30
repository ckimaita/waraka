using Avalonia;
using Avalonia.Controls;

namespace App.UI.Mail;

public partial class MessageHtmlView : UserControl
{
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
    private bool navigatingDocument;

    public MessageHtmlView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => InitializeWebView();
        DetachedFromVisualTree += (_, _) => { if (webView is not null) RenderHost.Children.Remove(webView); webView = null; PlainHost.IsVisible = true; };
        PropertyChanged += (_, args) =>
        {
            if (args.Property == HtmlProperty || args.Property == PlainTextProperty || args.Property == AllowRemoteContentProperty || args.Property == ForcePlainTextProperty)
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
                if (navigatingDocument && args.Request?.Scheme == "about") return;
                args.Cancel = true;
                await ConfirmLinkAsync(args.Request);
            };
            webView.NewWindowRequested += async (_, args) => { args.Handled = true; await ConfirmLinkAsync(args.Request); };
            webView.AdapterCreated += (_, _) => Navigate(Html);
            webView.NavigationCompleted += (_, args) => { navigatingDocument = false; PlainHost.IsVisible = ForcePlainText || !args.IsSuccess; RenderingCompleted?.Invoke(args.IsSuccess); };
            RenderHost.Children.Add(webView);
            Navigate(Html);
        }
        catch { if (webView is not null) RenderHost.Children.Remove(webView); webView = null; PlainHost.IsVisible = true; }
    }

    private void Navigate(string? html)
    {
        ContentText.Text = PlainText ?? (string.IsNullOrWhiteSpace(html) ? Localization.ResourceLocalizationService.Shared.GetString("NoMessageContent") : StripMarkup(html));
        if (webView is null) return;
        webView.IsVisible = !ForcePlainText;
        if (ForcePlainText) { PlainHost.IsVisible = true; return; }
        try
        {
            // The host adds an independent policy before any provided document markup.
            var policy = "default-src 'none'; script-src 'none'; object-src 'none'; frame-src 'none'; connect-src 'none'; form-action 'none'; base-uri 'none'; style-src 'none'; img-src " + (AllowRemoteContent ? "data: https: http:" : "data:") + ";";
            var document = "<!doctype html><meta http-equiv=\"Content-Security-Policy\" content=\"" + policy + "\"><meta name=\"referrer\" content=\"no-referrer\">" + (html ?? System.Net.WebUtility.HtmlEncode(ContentText.Text));
            navigatingDocument = true;
            webView.NavigateToString(document, new Uri("about:blank"));
            PlainHost.IsVisible = false;
        }
        catch { PlainHost.IsVisible = true; }
    }

    private async Task ConfirmLinkAsync(Uri? target)
    {
        if (target is null || target.Scheme is not ("http" or "https" or "mailto") || TopLevel.GetTopLevel(this) is not Window owner) return;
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
