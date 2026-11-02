using System.Text.Json;
using App.Mail.Rendering;
using App.UI.Localization;
using App.UI.Mail;
using Avalonia.Controls;
using Avalonia.Threading;

namespace App.Desktop;

internal static class NativeReaderLifecycleProbe
{
    internal static Window Create(SafeMessageRenderer renderer, string reportPath)
    {
        var status = new TextBlock { Text = ResourceLocalizationService.Shared.GetString("RendererProbeWaiting") };
        var parent = new Window { Title = ResourceLocalizationService.Shared.GetString("RendererProbeTitle"), Width = 640, Height = 480, Content = status };
        parent.Opened += async (_, _) =>
        {
            var completed = 0; string? error = null; Window? child = null;
            try
            {
                for (var cycle = 0; cycle < 10; cycle++)
                {
                    var reader = new MessageHtmlView { DocumentPolicy = renderer, Html = "<p>Synthetic lifecycle fixture</p>", PlainText = "Synthetic lifecycle fixture" };
                    var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    reader.RenderingCompleted += success => ready.TrySetResult(success);
                    child = new Window { Content = reader, Width = 640, Height = 480, RequestedThemeVariant = cycle % 2 == 0 ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark };
                    child.Show(parent);
                    if (!await ready.Task.WaitAsync(TimeSpan.FromSeconds(15))) throw new InvalidOperationException();
                    child.Content = null; await Task.Delay(50);
                    ready = new(TaskCreationOptions.RunContinuationsAsynchronously); child.Content = reader;
                    if (!await ready.Task.WaitAsync(TimeSpan.FromSeconds(15))) throw new InvalidOperationException();
                    reader.Html = "<p>Synthetic replacement navigation</p>";
                    child.Close(); child = null;
                    await Task.Delay(50); Dispatcher.UIThread.RunJobs(); completed++;
                }
            }
            catch (Exception exception) { error = exception.GetType().Name; }
            finally
            {
                child?.Close();
                await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(new { syntheticOnly = true, cycles = completed, reattachAndCloseDuringNavigation = completed == 10, error, passed = completed == 10 && error is null }));
                parent.Close();
            }
        };
        return parent;
    }
}
