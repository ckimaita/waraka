using System.Runtime.InteropServices;
using App.Core.Calendar;
using App.Platform.Notifications;
namespace App.IntegrationTests;

public sealed class WindowsCalendarNotificationTests
{
    [Fact]
    public async Task UnattachedNotifierFailsClosedAndNativeStructMatchesWindowsAbi()
    {
        var notifier = new WindowsDesktopNotifications(); Assert.False(notifier.IsAvailable); Assert.Equal(ReminderRequestResult.Unavailable, await notifier.RequestAsync("Fixture", "Fixture")); await notifier.ClearAsync();
        var data = typeof(WindowsDesktopNotifications).GetNestedType("DataBlock", System.Reflection.BindingFlags.NonPublic)!; Assert.Equal(IntPtr.Size == 8 ? 976 : 956, Marshal.SizeOf(data));
    }
}
