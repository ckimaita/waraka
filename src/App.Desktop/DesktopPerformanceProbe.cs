using System.Diagnostics;
using System.Text.Json;
using App.UI.Shell;
using Avalonia.Controls;
using Avalonia.Threading;

namespace App.Desktop;

/// <summary>Explicit synthetic-store startup measurement, never enabled during normal use.</summary>
internal static class DesktopPerformanceProbe
{
    public static void Start(Window window, ShellViewModel shell, string reportPath, Stopwatch startup, global::App.Data.Sqlite.SqliteWriteQueue? writes = null, bool exerciseScroll = false)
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
            var scrolling = exerciseScroll && writes is not null ? await MeasureScrollingAsync(window, shell, writes) : null;
            using var process = Process.GetCurrentProcess(); process.Refresh();
            var report = new
            {
                UsableUiMillisecondsFromMain = readyMilliseconds,
                WorkingSetBytes = process.WorkingSet64,
                PeakWorkingSetBytes = process.PeakWorkingSet64,
                LoadedRows = shell.ReadMail.Messages.Count,
                Scrolling = scrolling,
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
    private static async Task<object> MeasureScrollingAsync(Window window, ShellViewModel shell, global::App.Data.Sqlite.SqliteWriteQueue writes)
    {
        for (var page = 0; page < 9; page++) await shell.ReadMail.LoadMoreAsync();
        var list = ((MailPlaceholderView)shell.ActiveView).FindControl<ListBox>("MessageIndex") ?? throw new InvalidOperationException();
        var samples = new List<double>(); var maximumContainers = 0; var batches = 0;
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var writer = Task.Run(async () =>
        {
            try
            {
                for (var batch = 0; !stop.IsCancellationRequested; batch++)
                {
                    await writes.ExecuteAsync(async (connection, transaction, token) =>
                    {
                        await using var command = connection.CreateCommand(); command.Transaction = transaction;
                        command.CommandText = "UPDATE messages SET flags=CASE WHEN (flags&1)=0 THEN flags|1 ELSE flags&~1 END WHERE id IN (SELECT id FROM messages ORDER BY id LIMIT 50 OFFSET $offset)";
                        command.Parameters.AddWithValue("$offset", (batch % 100) * 50); await command.ExecuteNonQueryAsync(token);
                    }, stop.Token);
                    Interlocked.Increment(ref batches); await Task.Delay(20, stop.Token);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        });
        var clock = Stopwatch.StartNew();
        try
        {
            for (var frame = 0; frame < 120; frame++)
            {
                list.ScrollIntoView(frame % 2 == 0 ? shell.ReadMail.Messages.Count - 1 : 0);
                var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                window.RequestAnimationFrame(_ => completed.TrySetResult());
                await completed.Task.WaitAsync(TimeSpan.FromSeconds(2));
                samples.Add(clock.Elapsed.TotalMilliseconds); clock.Restart();
                maximumContainers = Math.Max(maximumContainers, Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(list).OfType<ListBoxItem>().Count());
            }
        }
        finally { await stop.CancelAsync(); await writer; }
        var ordered = samples.Order().ToArray();
        return new
        {
            Samples = samples.Count,
            CallbackIntervalP95Milliseconds = ordered[(int)Math.Ceiling(ordered.Length * .95) - 1],
            MaximumRealizedRows = maximumContainers,
            ControlledWriteBatches = batches,
            Scope = "Programmatic first/last scrolling of 500 cached rows while synthetic SQLite flag batches run. Animation-callback cadence is not GPU presentation time or live-provider sync certification."
        };
    }

}
