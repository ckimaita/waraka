using App.UI.Calendar;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using App.Data.Sqlite;
using App.Platform.Paths;
using Microsoft.Data.Sqlite;

namespace App.UI.HeadlessTests;

public sealed class CalendarGridTests
{
    [Fact]
    public async Task ActualMonthGridHasSevenColumnsInBothThemesAtMinimumWindowSize()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "waraka-calendar-grid-" + Guid.NewGuid().ToString("N")));
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
            await session.Dispatch(async () =>
            {
                using var host = App.Desktop.Program.CreateHost(new AppPaths(root), []); await Task.Run(() => host.Services.GetRequiredService<SqliteDatabase>().InitializeAsync());
                var model = host.Services.GetRequiredService<CalendarViewModel>(); await model.InitializeAsync(); model.Mode = 2; await model.RefreshAsync();
                var view = host.Services.GetRequiredService<CalendarView>(); var window = new Window { Content = view, Width = 1024, Height = 768 }; window.Show(); Dispatcher.UIThread.RunJobs();
                try
                {
                    foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
                    {
                        window.RequestedThemeVariant = theme; Dispatcher.UIThread.RunJobs();
                        Assert.Contains(view.GetVisualDescendants().OfType<UniformGrid>(), p => p.Columns == 7);
                        Assert.Equal(42, model.Days.Count); Assert.True(view.Bounds.Width <= 1024); Assert.True(view.Bounds.Height <= 768);
                    }
                }
                finally { window.Close(); }
                return true;
            }, CancellationToken.None);
        }
        finally
        {
            SqliteConnection.ClearAllPools(); if (Path.GetDirectoryName(root) == Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) && Path.GetFileName(root).StartsWith("waraka-calendar-grid-", StringComparison.Ordinal) && Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
