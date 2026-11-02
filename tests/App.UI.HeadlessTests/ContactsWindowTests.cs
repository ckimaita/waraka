using App.Core.Contacts;
using App.Data.Sqlite;
using App.Platform.Paths;
using App.UI.Contacts;
using App.UI.Localization;
using App.UI.Shell;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace App.UI.HeadlessTests;

public sealed class ContactsWindowTests
{
    [Fact]
    public async Task UnsavedCalendarChangesUseTheSharedWindowCloseGuard()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "waraka-calendar-window-" + Guid.NewGuid().ToString("N")));
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder)); await session.Dispatch(async () =>
            {
                using var host = App.Desktop.Program.CreateHost(new AppPaths(root), []); await Task.Run(() => host.Services.GetRequiredService<SqliteDatabase>().InitializeAsync()); var model = host.Services.GetRequiredService<App.UI.Calendar.CalendarViewModel>(); await model.InitializeAsync(); var shell = host.Services.GetRequiredService<ShellViewModel>(); shell.Navigate(ShellDestination.Calendar); var window = host.Services.GetRequiredService<App.Desktop.MainWindow>(); window.Show(); await model.WaitForIdleAsync(); model.New(); model.Summary = "Unsaved appointment";
                try { Assert.True(shell.HasUnsavedCalendar); window.Close(); Dispatcher.UIThread.RunJobs(); var prompt = Assert.Single(window.OwnedWindows); var discard = prompt.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, ResourceLocalizationService.Shared.GetString("ContactsDiscard"))); discard.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); for (var i = 0; i < 100 && window.IsVisible; i++) await Task.Delay(10); Assert.False(window.IsVisible); Assert.False(model.IsDirty); }
                finally { foreach (var owned in window.OwnedWindows.ToArray()) owned.Close(); model.DiscardEdit(); window.Close(); }
                return true;
            }, CancellationToken.None);
        }
        finally { SqliteConnection.ClearAllPools(); if (Path.GetDirectoryName(root) == Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) && Path.GetFileName(root).StartsWith("waraka-calendar-window-", StringComparison.Ordinal) && Directory.Exists(root)) Directory.Delete(root, true); }
    }
    [Fact]
    public async Task ContactCardsFitMinimumWindowAndUnsavedEditsRequireExplicitDiscardOnClose()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "waraka-contact-window-" + Guid.NewGuid().ToString("N")));
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
            await session.Dispatch(async () =>
            {
                using var host = App.Desktop.Program.CreateHost(new AppPaths(root), []); await Task.Run(() => host.Services.GetRequiredService<SqliteDatabase>().InitializeAsync());
                await host.Services.GetRequiredService<ILocalContactStore>().SaveAsync(new(0, string.Concat(Enumerable.Repeat("Long name ", 20)), ["friend@example.test", "other@example.test"], ["+1 555 0100"], "Notes"));
                var model = host.Services.GetRequiredService<ContactsViewModel>(); await model.RefreshAsync(); model.Selected = Assert.Single(model.Items);
                var shell = host.Services.GetRequiredService<ShellViewModel>(); shell.Navigate(ShellDestination.Contacts); var window = host.Services.GetRequiredService<App.Desktop.MainWindow>(); window.Width = 1024; window.Height = 768; window.Show(); await model.WaitForIdleAsync(); model.Selected = Assert.Single(model.Items); Dispatcher.UIThread.RunJobs();
                try
                {
                    var page = Assert.IsType<ContactsView>(shell.ActiveView);
                    foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
                    {
                        window.RequestedThemeVariant = theme; Dispatcher.UIThread.RunJobs(); Assert.True(page.Bounds.Width <= 1024); Assert.True(page.Bounds.Height <= 768);
                        var name = page.GetVisualDescendants().OfType<SelectableTextBlock>().Single(t => t.Text == model.Selected.DisplayName); Assert.True(name.Bounds.Width <= page.Bounds.Width - 300);
                    }
                    model.Edit(); model.DisplayName = "Unsaved change"; Assert.True(shell.HasUnsavedContacts); window.Close(); Dispatcher.UIThread.RunJobs();
                    var prompt = Assert.Single(window.OwnedWindows); var keep = prompt.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, ResourceLocalizationService.Shared.GetString("ContactsKeepEditing"))); keep.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    for (var i = 0; i < 100 && window.OwnedWindows.Count > 0; i++) await Task.Delay(10); Assert.True(window.IsVisible); Assert.True(model.IsDirty);
                    for (var i = 0; i < 100 && window.OwnedWindows.Count == 0; i++) { window.Close(); await Task.Delay(10); }
                    Dispatcher.UIThread.RunJobs(); prompt = Assert.Single(window.OwnedWindows); var discard = prompt.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, ResourceLocalizationService.Shared.GetString("ContactsDiscard"))); discard.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    for (var i = 0; i < 100 && window.IsVisible; i++) await Task.Delay(10); Assert.False(window.IsVisible); Assert.False(model.IsDirty);
                }
                finally { foreach (var owned in window.OwnedWindows.ToArray()) owned.Close(); model.DiscardEdit(); window.Close(); }
                return true;
            }, CancellationToken.None);
        }
        finally { SqliteConnection.ClearAllPools(); if (Path.GetDirectoryName(root) == Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) && Path.GetFileName(root).StartsWith("waraka-contact-window-", StringComparison.Ordinal) && Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
