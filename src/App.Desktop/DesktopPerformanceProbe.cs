using System.Diagnostics;
using System.Text.Json;
using App.UI.Shell;
using Avalonia.Controls;
using Avalonia.Threading;

namespace App.Desktop;

/// <summary>Explicit synthetic-store startup measurement, never enabled during normal use.</summary>
internal static class DesktopPerformanceProbe
{
    public static void Start(Window window, ShellViewModel shell, string reportPath, Stopwatch startup)
    {
        var writing = false;
        async void Check(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (writing || !shell.ReadMail.State.IsUsable || shell.ReadMail.Messages.Count == 0 || shell.ReadMail.SelectedMessageBody is null) return;
            writing = true;
            shell.ReadMail.PropertyChanged -= Check;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            var readyMilliseconds = startup.Elapsed.TotalMilliseconds;
            // Include loaded native/UI components and a short steady-state observation.
            await Task.Delay(1000);
            using var process = Process.GetCurrentProcess(); process.Refresh();
            var report = new
            {
                UsableUiMillisecondsFromMain = readyMilliseconds,
                WorkingSetBytes = process.WorkingSet64,
                PeakWorkingSetBytes = process.PeakWorkingSet64,
                LoadedRows = shell.ReadMail.Messages.Count,
                StartupStagesMilliseconds = Program.StartupStages,
                OS = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                Architecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
                Scope = "Native desktop startup against an explicitly generated synthetic store. Excludes process-launch overhead; OS disk caches are not flushed. No scrolling, live sync or full attachment-byte workload certification."
            };
            await Task.Run(async () =>
            {
                var output = Path.GetFullPath(reportPath); Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                await File.WriteAllTextAsync(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            });
            window.Close();
        }
        shell.ReadMail.PropertyChanged += Check;
        Check(null, new("State"));
    }
}
