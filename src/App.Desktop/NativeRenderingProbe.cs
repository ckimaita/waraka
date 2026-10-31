using App.Core.Providers;
using App.Mail.Rendering;
using App.UI.Localization;
using App.UI.Mail;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace App.Desktop;

/// <summary>Explicit local-only S1 probe. Normal startup never creates or seeds fixture mail.</summary>
public static class NativeRenderingProbe
{
    public static Window Create(SafeMessageRenderer renderer, string? reportPath = null)
    {
        var strings = ResourceLocalizationService.Shared;
        var sample = strings.GetString("RendererProbeSample"); var encoded = System.Net.WebUtility.HtmlEncode(sample);
        var body = renderer.Render(new MessageContent("probe", sample, "<h1>" + encoded + "</h1><table><tr><th>" + encoded + "</th></tr><tr><td>" + encoded + "</td></tr></table><script>document.body.innerText='UNSAFE_SCRIPT_EXECUTED'</script><img src='https://example.invalid/tracker'>", []));
        var status = new TextBlock { Text = strings.GetString("RendererProbeWaiting"), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var view = new MessageHtmlView { Html = body.SanitizedHtml, PlainText = body.PlainText };
        view.ProbeDiagnostic += Console.WriteLine;
        var panel = new DockPanel { Margin = new Thickness(24) }; DockPanel.SetDock(status, Dock.Top); panel.Children.Add(status); panel.Children.Add(view);
        var window = new Window { Title = strings.GetString("RendererProbeTitle"), Width = 900, Height = 650, Content = panel };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        var finished = false;
        async void Complete(bool success)
        {
            if (finished) return;
            finished = true; timer.Stop(); status.Text = strings.GetString(success ? "RendererProbeReady" : "RendererProbeFallback");
            if (!success) view.ForcePlainText = true;
            if (reportPath is not null)
            {
                await System.Threading.Tasks.Task.Delay(100);
                var report = new
                {
                    NativeNavigationSucceeded = success,
                    PlainTextFallback = view.ForcePlainText,
                    FixtureTextPresent = !string.IsNullOrWhiteSpace(view.PlainText),
                    Scope = "Synthetic native smoke result only; no real-newsletter corpus, script execution or remote-request certification."
                };
                await System.Threading.Tasks.Task.Run(async () =>
                {
                    var path = System.IO.Path.GetFullPath(reportPath); System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                    await System.IO.File.WriteAllTextAsync(path, System.Text.Json.JsonSerializer.Serialize(report));
                });
                panel.Children.Remove(view);
                await System.Threading.Tasks.Task.Delay(200);
                window.Close();
            }
        }
        timer.Tick += (_, _) => Complete(false);
        view.RenderingCompleted += Complete;
        window.Opened += (_, _) => timer.Start(); window.Closed += (_, _) => timer.Stop(); return window;
    }
}
