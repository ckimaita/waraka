using NodaTime;
namespace App.Core.Calendar;

public sealed record CalendarReminderInstance(string Key, Instant Due, CalendarInstance Instance);
public sealed record CalendarReminderRow(long Id, long EventId, string? Summary, Instant Due, string State);
public enum ReminderRequestResult { Requested, Unavailable, Failed }
public interface ICalendarReminderNotifier { bool IsAvailable { get; } Task<ReminderRequestResult> RequestAsync(int count, CancellationToken token = default); }
public interface ICalendarReminderWorker { Task ProcessAsync(CancellationToken token = default); }
public interface ICalendarReminderSettings
{
    Task<bool> IsEnabledAsync(CancellationToken token = default);
    Task SetEnabledAsync(bool enabled, CancellationToken token = default);
    Task<IReadOnlyList<CalendarReminderRow>> ListAsync(CancellationToken token = default);
}
