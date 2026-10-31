using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using App.Core.Mail;
using App.Core.Providers;
using App.Core.Time;
using App.Mail.Rendering;
using App.UI.Localization;
using App.UI.Mail;
using App.UI.Shell;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace App.Desktop;

/// <summary>Opt-in synthetic reader checks. Uses only an isolated store and loopback image server.</summary>
internal static class NativeReaderUsabilityProbe
{
    public static async Task<Window> CreateAsync(SafeMessageRenderer renderer, string reportPath)
    {
        var server = await Task.Run(() => new ImageServer());
        var model = new ReadMailViewModel(new Fixture(renderer, server.Url), new SystemAppClock());
        var mail = new MailPlaceholderView { DataContext = model };
        var window = new Window { RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light, Content = mail, Width = 1024, Height = 768, Title = ResourceLocalizationService.Shared.GetString("RendererProbeTitle") };
        var reader = mail.FindControl<MessageHtmlView>("MessageReader")!;
        var rendered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.RenderingCompleted += success => rendered.TrySetResult(success);
        window.Opened += async (_, _) =>
        {
            var results = new Dictionary<string, bool>(); string? error = null;
            try
            {
                results["InitialNativeRender"] = await rendered.Task.WaitAsync(TimeSpan.FromSeconds(18));
                await Task.Delay(100);
                var native = reader.GetVisualDescendants().OfType<NativeWebView>().Single();
                results["BodyHasBoundedViewport"] = native.Bounds.Height > 100 && !reader.GetVisualAncestors().Any(a => a is ScrollViewer);
                results["RemoteImageInitiallyBlocked"] = server.Requests == 0;
                rendered = new(TaskCreationOptions.RunContinuationsAsynchronously);
                window.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
                results["DarkThemeRendersWithoutMessageChange"] = await rendered.Task.WaitAsync(TimeSpan.FromSeconds(18));
                results["DarkBodyAndLinksMatchTheme"] = Decode(await native.InvokeScript("getComputedStyle(document.body).color+'|'+getComputedStyle(document.body).backgroundColor+'|'+getComputedStyle(document.querySelector('a')).color")) == "rgb(232, 237, 247)|rgb(17, 27, 46)|rgb(165, 180, 252)";
                var selection = await native.InvokeScript("(()=>{const p=document.querySelector('p');const r=document.createRange();r.selectNodeContents(p);const s=window.getSelection();s.removeAllRanges();s.addRange(r);return s.toString();})()");
                results["HtmlTextSelectable"] = Decode(selection) == "Selectable fixture text";
                await native.InvokeScript("document.querySelector('a').click()");
                await Task.Delay(200);
                var confirmation = window.OwnedWindows.FirstOrDefault();
                results["LinkShowsRealUrlConfirmation"] = confirmation?.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == server.Url + "link") == true;
                confirmation?.Close();
                results["LinkNeverFetchedInsideReader"] = server.Requests == 0;
                rendered = new(TaskCreationOptions.RunContinuationsAsynchronously);
                model.BlockRemoteImages = false; await model.LoadBodyAsync(model.SelectedMessage?.Id);
                results["LoadImagesRendersAgain"] = await rendered.Task.WaitAsync(TimeSpan.FromSeconds(18));
                await Task.Delay(300);
                results["AuthorizedRemoteImageDecoded"] = Decode(await native.InvokeScript("String(document.querySelector('img').naturalWidth)")) == "1" && server.Requests == 1;
                model.ShowPlainText = true;
                results["PlainTextSelectable"] = reader.FindControl<TextBlock>("ContentText") is SelectableTextBlock;
                rendered = new(TaskCreationOptions.RunContinuationsAsynchronously); model.ShowPlainText = false;
                results["HtmlReturnsAfterPlainText"] = await rendered.Task.WaitAsync(TimeSpan.FromSeconds(18));
                results["RecipientsVisible"] = model.ToRecipients.Contains("second@example.test", StringComparison.Ordinal) && model.HasCcRecipients;
                results["MessageAttachmentsVisible"] = model.HasMessageAttachments && mail.GetVisualDescendants().OfType<SelectableTextBlock>().Any(t => t.Text == "fixture.pdf");
                rendered = new(TaskCreationOptions.RunContinuationsAsynchronously);
                window.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
                results["LightThemeReturnsWithoutMessageChange"] = await rendered.Task.WaitAsync(TimeSpan.FromSeconds(18))
                    && Decode(await native.InvokeScript("getComputedStyle(document.body).color+'|'+getComputedStyle(document.body).backgroundColor")) == "rgb(23, 32, 51)|rgb(255, 255, 255)";
                results["ThemeSwitchRetainsNativeController"] = ReferenceEquals(native, reader.GetVisualDescendants().OfType<NativeWebView>().Single());
            }
            catch (Exception exception) { error = exception.GetType().Name; }
            finally
            {
                foreach (var child in window.OwnedWindows.ToArray()) child.Close();
                await server.DisposeAsync();
                var report = new { AllPassed = error is null && results.Count == 16 && results.Values.All(p => p), Results = results, RequestPaths = server.Paths.ToArray(), ErrorType = error, Scope = "Synthetic Windows reader viewport, DOM selection, link confirmation, explicit remote-image load, recipients and attachment presentation. Not real-newsletter or other-OS acceptance." };
                await Task.Run(async () => await File.WriteAllTextAsync(Path.GetFullPath(reportPath), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true })));
                window.Close();
            }
        };
        return window;
    }
    private static string? Decode(string? value) => value is null ? null : JsonSerializer.Deserialize<string>(value);
    private sealed class Fixture(SafeMessageRenderer renderer, string url) : IReadMailService
    {
        public Task<IReadOnlyList<MailFolder>> LoadFoldersAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MailFolder>>([new("inbox", "Inbox", "inbox", true)]);
        public Task<IReadOnlyList<MailMessage>> LoadWindowAsync(MailWindowRequest request, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MailMessage>>([new("fixture", "inbox", null, "Fixture", "sender@example.test", null, null, new HashSet<string>(), true, null, "Fixture Sender")]);
        public Task<MailMessageBody> LoadBodyAsync(string messageId, bool allowRemoteContent = false, CancellationToken cancellationToken = default) => Task.FromResult(renderer.Render(new MessageContent(messageId, "Selectable fixture text", "<p>Selectable fixture text</p><a href='" + url + "link'>Fixture link</a><img src='" + url + "image.png'>", [new("part", "fixture.pdf", "application/pdf", 100)], new([], ["first@example.test", "second@example.test"], ["cc@example.test"], null)), allowRemoteContent));
        public Task<IReadOnlyList<MailMessage>> SearchAsync(string query, int limit = 100, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MailMessage>>([]);
    }
    private sealed class ImageServer : IAsyncDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stop = new();
        private readonly Task running;
        public System.Collections.Concurrent.ConcurrentQueue<string> Paths { get; } = new();
        private int requests;
        public int Requests => Volatile.Read(ref requests);
        public string Url { get; }
        public ImageServer()
        {
            listener.Start(); Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/";
            running = RunAsync();
        }
        private async Task RunAsync()
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    using var client = await listener.AcceptTcpClientAsync(stop.Token);
                    await using var stream = client.GetStream(); using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                    var line = await reader.ReadLineAsync(stop.Token); if (line is null) continue;
                    while (!string.IsNullOrEmpty(await reader.ReadLineAsync(stop.Token))) { }
                    Paths.Enqueue(line.Split(' ').ElementAtOrDefault(1) ?? "unknown");
                    Interlocked.Increment(ref requests);
                    var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
                    await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: image/png\r\nCache-Control: no-store\r\nContent-Length: " + png.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\r\nConnection: close\r\n\r\n"), stop.Token);
                    await stream.WriteAsync(png, stop.Token);
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or IOException) { }
        }
        public async ValueTask DisposeAsync() { await stop.CancelAsync(); listener.Stop(); await running; stop.Dispose(); }
    }
}
