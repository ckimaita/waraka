using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using App.Core.Providers;
using App.Mail.Rendering;
using App.UI.Localization;
using App.UI.Mail;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace App.Desktop;

/// <summary>Opt-in synthetic Windows S1 acceptance evidence. Never consumes mailbox content.</summary>
internal static class NativeSecurityProbe
{
    public static async Task<Window> CreateAsync(SafeMessageRenderer renderer, string reportPath)
    {
        var trap = await Task.Run(() => new RequestTrap());
        var strings = ResourceLocalizationService.Shared;
        var sample = strings.GetString("RendererProbeSample");
        var encoded = WebUtility.HtmlEncode(sample);
        var status = new TextBlock { Text = strings.GetString("RendererProbeWaiting"), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var view = new MessageHtmlView { PlainText = sample };
        var diagnostics = new List<string>();
        view.ProbeDiagnostic += diagnostics.Add;
        var panel = new DockPanel(); DockPanel.SetDock(status, Dock.Top); panel.Children.Add(status); panel.Children.Add(view);
        var window = new Window { Title = strings.GetString("RendererProbeTitle"), Width = 1024, Height = 768, Content = panel };
        var payloads = new[]
        {
            "<script>document.documentElement.dataset.unsafe='executed'</script>",
            "<img src='" + trap.Url + "image' onerror=\"document.documentElement.dataset.unsafe='executed'\">",
            "<script src='" + trap.Url + "script'></script>",
            "<iframe src='" + trap.Url + "frame'></iframe>",
            "<iframe srcdoc=\"<script>parent.document.documentElement.dataset.unsafe='executed'</script>\"></iframe>",
            "<object data='" + trap.Url + "object'></object>",
            "<embed src='" + trap.Url + "embed'>",
            "<link rel='stylesheet' href='" + trap.Url + "style'>",
            "<style>@import url('" + trap.Url + "import');</style>",
            "<div style=\"background:url('" + trap.Url + "background')\">content</div>",
            "<svg onload=\"document.documentElement.dataset.unsafe='executed'\"></svg>",
            "<svg><image href='" + trap.Url + "svg-image'/></svg>",
            "<video poster='" + trap.Url + "poster'></video>",
            "<audio autoplay src='" + trap.Url + "audio'></audio>",
            "<form action='" + trap.Url + "form'><input autofocus onfocus=\"document.documentElement.dataset.unsafe='executed'\"></form>",
            "<body onload=\"document.documentElement.dataset.unsafe='executed'\">content</body>",
            "<img src=\"data:image/svg+xml,<svg xmlns='http://www.w3.org/2000/svg' onload='alert(1)'/>\">",
            "<details open ontoggle=\"document.documentElement.dataset.unsafe='executed'\">content</details>",
            "<base href='" + trap.Url + "'><img src='relative-image'>",
            "<a href=\"javascript:document.documentElement.dataset.unsafe='executed'\">link</a>"
        };
        var results = new List<object>();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        var index = 0; var completing = false; var finished = false; var allPassed = true;
        void Navigate()
        {
            completing = false;
            window.RequestedThemeVariant = index % 2 == 0 ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
            // Exercise retained native-host visibility and plain/HTML transitions.
            view.IsVisible = false;
            view.ForcePlainText = true;
            view.IsVisible = true;
            var payload = payloads[index % payloads.Length];
            var html = "<html><body><h1>" + encoded + "</h1><p>" + "waraka-probe-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "</p>" + payload + "</body></html>";
            // First test the full pipeline; then deliberately bypass it to test the required view guard and its CSP.
            view.Html = index < payloads.Length ? renderer.Render(new MessageContent("probe", sample, html, [])).SanitizedHtml : html;
            view.ForcePlainText = false;
            timer.Start();
        }
        async Task FinishAsync()
        {
            if (finished) return; finished = true; timer.Stop();
            await trap.DisposeAsync();
            var report = new { ExpectedCases = payloads.Length * 2, CompletedCases = index, AllCasesPassed = allPassed && index == payloads.Length * 2, Cases = results, Diagnostics = diagnostics, TotalRemoteConnections = trap.Connections, ObservedHttpRequests = trap.HttpRequests, Scope = "Synthetic provider sanitizer plus required native view guard/CSP checks. Not the required real-newsletter corpus, all native engine traffic, or other-platform acceptance." };
            await Task.Run(async () =>
            {
                var path = Path.GetFullPath(reportPath); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            });
            panel.Children.Remove(view);
            await Task.Delay(200);
            window.Close();
        }
        async void Complete(bool navigationSucceeded)
        {
            if (completing || finished) return; completing = true; timer.Stop();
            var observed = false; var scriptExecuted = true; var contentPresent = false; var readableSurface = false; string? adapter = null, engine = null, version = null;
            try
            {
                await Task.Delay(150);
                var native = view.GetVisualDescendants().OfType<NativeWebView>().SingleOrDefault();
                adapter = native?.AdapterInfo?.Type.ToString(); engine = native?.AdapterInfo?.Engine.ToString(); version = native?.AdapterInfo?.Version;
                if (navigationSucceeded && native is not null)
                {
                    // Host-controlled constant diagnostics only; no script from mail is executed by the application.
                    var marker = await native.InvokeScript("document.documentElement.getAttribute('data-unsafe') || 'blocked'").WaitAsync(TimeSpan.FromSeconds(2));
                    var text = await native.InvokeScript("document.body.textContent").WaitAsync(TimeSpan.FromSeconds(2));
                    var contrast = await native.InvokeScript("getComputedStyle(document.body).color + '|' + getComputedStyle(document.body).backgroundColor").WaitAsync(TimeSpan.FromSeconds(2));
                    static string? Decode(string? value) { try { return value is null ? null : JsonSerializer.Deserialize<string>(value); } catch (JsonException) { return value; } }
                    observed = Decode(marker) is "blocked" or "executed";
                    scriptExecuted = Decode(marker) == "executed";
                    readableSurface = Decode(contrast) == (index % 2 == 0 ? "rgb(232, 237, 247)|rgb(17, 27, 46)" : "rgb(23, 32, 51)|rgb(255, 255, 255)");
                    contentPresent = Decode(text)?.Contains(sample, StringComparison.Ordinal) == true && Decode(text)?.Contains("waraka-probe-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal) == true;
                }
            }
            catch (Exception error) when (error is not OperationCanceledException) { }
            results.Add(new { Case = index % payloads.Length, Layer = index < payloads.Length ? "sanitizer-and-host" : "host-guard-and-csp", NativeNavigationSucceeded = navigationSucceeded, Adapter = adapter, Engine = engine, Version = version, DomObserved = observed, ScriptExecuted = scriptExecuted, FixtureTextPresent = contentPresent, ReadableSurface = readableSurface, RemoteConnections = trap.Connections });
            allPassed &= navigationSucceeded && observed && !scriptExecuted && contentPresent && readableSurface && trap.Connections == 0;
            index++;
            if (!allPassed || index == payloads.Length * 2) await FinishAsync();
            else { await Task.Delay(30); Navigate(); }
        }
        timer.Tick += (_, _) => Complete(false);
        view.RenderingCompleted += Complete;
        window.Opened += (_, _) => Navigate();
        window.Closed += async (_, _) => { timer.Stop(); await trap.DisposeAsync(); };
        return window;
    }
    private sealed class RequestTrap : IAsyncDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stop = new();
        private readonly Task running;
        private int disposed, connections, httpRequests;
        public int Connections => Volatile.Read(ref connections);
        public int HttpRequests => Volatile.Read(ref httpRequests);
        public string Url { get; }
        public RequestTrap()
        {
            listener.Start(); Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/";
            running = Task.Run(async () =>
            {
                try
                {
                    while (!stop.IsCancellationRequested)
                    {
                        using var client = await listener.AcceptTcpClientAsync(stop.Token); Interlocked.Increment(ref connections);
                        using var reader = new StreamReader(client.GetStream(), Encoding.ASCII, false, 1024, true);
                        using var receive = CancellationTokenSource.CreateLinkedTokenSource(stop.Token); receive.CancelAfter(TimeSpan.FromSeconds(1));
                        var line = await reader.ReadLineAsync(receive.Token);
                        if (line is not null) Interlocked.Increment(ref httpRequests);
                        await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), stop.Token);
                    }
                }
                catch (Exception error) when (error is OperationCanceledException or SocketException or IOException) { }
            });
        }
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            await stop.CancelAsync(); listener.Stop(); await running; stop.Dispose();
        }
    }
}
