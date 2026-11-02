using App.Core.Calendar;
using App.Platform.Notifications;
using App.UI.Localization;
using Microsoft.Extensions.Hosting;
namespace App.Desktop;

public sealed class CalendarReminderNotifier(WindowsDesktopNotifications native, ILocalizationService strings) : ICalendarReminderNotifier
{
    public bool IsAvailable => native.IsAvailable;
    public Task<ReminderRequestResult> RequestAsync(int count, CancellationToken token = default) => native.RequestAsync(strings.GetString("CalendarReminderNotificationTitle"), ResourceLocalizationService.Shared.Format("CalendarReminderNotificationBody", count), token);
}
public sealed class CalendarNotificationLifetime(WindowsDesktopNotifications native) : IHostedService
{
    public Task StartAsync(CancellationToken token) => Task.CompletedTask;
    public Task StopAsync(CancellationToken token) => native.ClearAsync();
}
