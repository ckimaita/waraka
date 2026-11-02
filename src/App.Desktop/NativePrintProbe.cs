using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using App.Core.Mail;
using App.Core.Providers;
using App.Mail.Rendering;
using App.UI.Localization;
using App.UI.Mail;
using Avalonia.Controls;
using Avalonia.Threading;
using NodaTime;

namespace App.Desktop;

internal static class NativePrintProbe
{
    internal static Window Create(SafeMessageRenderer renderer, string reportPath)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); var remoteRequests = 0;
        var stop = new CancellationTokenSource();
        var trap = Task.Run(async () =>
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    using var client = await listener.AcceptTcpClientAsync(stop.Token); Interlocked.Increment(ref remoteRequests);
                    await client.GetStream().WriteAsync("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), stop.Token);
                }
            }
            catch (Exception error) when (error is OperationCanceledException or SocketException or IOException) { }
        });
        var message = new MailMessage("print-probe", "synthetic", null, "Print fixture — Français العربية 日本語", "sender@example.test", null, 7, new HashSet<string>(), false, null, "Synthetic Sender", Instant.FromUtc(2026, 11, 1, 12, 0));
        var paragraphs = string.Concat(Enumerable.Range(0, 180).Select(i => "<p>" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + " — Synthetic multipage print content. Français العربية 日本語.</p>"));
        var body = renderer.Render(new MessageContent(message.Id, "Synthetic multipage content", paragraphs + "<img src='http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/blocked'><script>alert(1)</script>", [], new MailReplyContext([], ["first@example.test", "second@example.test"], ["cc@example.test"], null, [])));
        var window = new MessagePrintWindow(MessagePrintDocument.Create(message, body, renderer, ResourceLocalizationService.Shared));
        var done = false;
        var deadline = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
        async Task FinishAsync(bool ready, bool pdf, int pages, long bytes)
        {
            if (done) return; done = true; deadline.Stop();
            await stop.CancelAsync(); listener.Stop(); await trap;
            await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(new { syntheticOnly = true, nativeReady = ready, pdfProduced = pdf, pages, bytes, remoteRequests, passed = ready && pdf && pages > 1 && remoteRequests == 0 }));
            stop.Dispose(); window.Close();
        }
        deadline.Tick += async (_, _) => await FinishAsync(false, false, 0, 0);
        window.HostReady += async browser =>
        {
            try
            {
                using var pdf = await browser.PrintToPdfStreamAsync().WaitAsync(TimeSpan.FromSeconds(15));
                using var output = new MemoryStream(); var buffer = new byte[65536]; int read;
                while ((read = await pdf.ReadAsync(buffer)) > 0) { if (output.Length + read > 10_485_760) throw new InvalidDataException(); await output.WriteAsync(buffer.AsMemory(0, read)); }
                var bytes = output.ToArray();
                var pages = System.Text.RegularExpressions.Regex.Matches(Encoding.Latin1.GetString(bytes), @"/Type\s*/Page\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)).Count;
                await FinishAsync(true, bytes.AsSpan().StartsWith("%PDF-"u8), pages, bytes.Length);
            }
            catch { await FinishAsync(true, false, 0, 0); }
        };
        window.Opened += (_, _) => deadline.Start();
        return window;
    }
}
