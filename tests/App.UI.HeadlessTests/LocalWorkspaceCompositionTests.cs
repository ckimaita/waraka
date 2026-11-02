using App.Core.Contacts;
using App.Core.Calendar;
using App.Data.Sqlite;
using App.Platform.Paths;
using App.UI.Shell;
using Avalonia.Controls;
using Avalonia.Headless;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.Sqlite;

namespace App.UI.HeadlessTests;

public sealed class LocalWorkspaceCompositionTests
{
    [Fact]
    public async Task ProductionHostWiresUsableLocalPagesWithoutAMailAccount()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "waraka-workspace-test-" + Guid.NewGuid().ToString("N")));
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
            await session.Dispatch(async () =>
            {
                using var host = App.Desktop.Program.CreateHost(new AppPaths(root), []);
                await Task.Run(() => host.Services.GetRequiredService<SqliteDatabase>().InitializeAsync());
                await host.Services.GetRequiredService<ILocalContactStore>().SaveAsync(new(0, "Personal", ["personal@example.test"], [], ""));
                var contactsModel = host.Services.GetRequiredService<App.UI.Contacts.ContactsViewModel>(); await contactsModel.RefreshAsync();
                var calendarModel = host.Services.GetRequiredService<App.UI.Calendar.CalendarViewModel>(); await calendarModel.InitializeAsync();
                var shell = host.Services.GetRequiredService<ShellViewModel>();
                shell.Navigate(ShellDestination.Contacts); var contacts = Assert.IsType<App.UI.Contacts.ContactsView>(shell.ActiveView); Assert.Single(contactsModel.Items);
                shell.Navigate(ShellDestination.Calendar); var calendar = Assert.IsType<App.UI.Calendar.CalendarView>(shell.ActiveView); Assert.Single(calendarModel.Calendars);
                return true;
            }, CancellationToken.None);

        }
        finally
        {
            SqliteConnection.ClearAllPools(); var parent = Path.GetFullPath(Path.GetTempPath());
            if (Path.GetDirectoryName(root) == parent.TrimEnd(Path.DirectorySeparatorChar) && Path.GetFileName(root).StartsWith("waraka-workspace-test-", StringComparison.Ordinal) && Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
