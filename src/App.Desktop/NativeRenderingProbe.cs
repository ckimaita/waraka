using App.Core.Providers;
using App.Mail.Rendering;
using App.UI.Localization;
using App.UI.Mail;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace App.Desktop;

/// <summary>Explicit local-only S1 probe. Normal startup never creates or seeds fixture mail.</summary>
internal static class NativeRenderingProbe
{
    public static Window Create(SafeMessageRenderer renderer)
    {
        var strings = ResourceLocalizationService.Shared;
        var sample = strings.GetString("RendererProbeSample"); var encoded = System.Net.WebUtility.HtmlEncode(sample);
        var body = renderer.Render(new MessageContent("probe", sample, "<h1>" + encoded + "</h1><table><tr><th>" + encoded + "</th></tr><tr><td>" + encoded + "</td></tr></table><script>document.body.innerText='UNSAFE_SCRIPT_EXECUTED'</script><img src='https://example.invalid/tracker'>", []));
        var status = new TextBlock { Text = strings.GetString("RendererProbeWaiting"), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var view = new MessageHtmlView { Html = body.SanitizedHtml, PlainText = body.PlainText };
        var panel = new DockPanel { Margin = new Thickness(24) }; DockPanel.SetDock(status, Dock.Top); panel.Children.Add(status); panel.Children.Add(view);
        var window = new Window { Title = strings.GetString("RendererProbeTitle"), Width = 900, Height = 650, Content = panel };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        timer.Tick += (_, _) => { timer.Stop(); status.Text = strings.GetString("RendererProbeFallback"); view.ForcePlainText = true; };
        view.RenderingCompleted += success => { timer.Stop(); status.Text = strings.GetString(success ? "RendererProbeReady" : "RendererProbeFallback"); };
        window.Opened += (_, _) => timer.Start(); window.Closed += (_, _) => timer.Stop(); return window;
    }
}
