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
                var card = "BEGIN:VCARD\r\nVERSION:4.0\r\nUID:urn:test:transfer\r\nFN:Imported\r\nEMAIL:imported@example.test\r\nEND:VCARD\r\n";
                await using (var input = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(card))) await contactsModel.ImportAsync(input);
                Assert.Equal(2, contactsModel.Items.Count);
                await using (var repeated = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(card))) await contactsModel.ImportAsync(repeated);
                Assert.Equal(2, contactsModel.Items.Count);
                var exported = await contactsModel.ExportAsync(); Assert.NotNull(exported); Assert.Equal(2, host.Services.GetRequiredService<App.Core.Contacts.IContactDocumentCodec>().ReadMany(System.Text.Encoding.UTF8.GetString(exported)).Count);
                var calendarModel = host.Services.GetRequiredService<App.UI.Calendar.CalendarViewModel>(); await calendarModel.InitializeAsync();
                var shell = host.Services.GetRequiredService<ShellViewModel>();
                shell.Navigate(ShellDestination.Contacts); var contacts = Assert.IsType<App.UI.Contacts.ContactsView>(shell.ActiveView); Assert.Equal(2, contactsModel.Items.Count);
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
