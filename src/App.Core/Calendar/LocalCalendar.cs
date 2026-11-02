namespace App.Core.Calendar;

public sealed record LocalCalendar(long Id, string Name, string? Color);
public sealed record StoredCalendarEvent(long Id, long CalendarId, CalendarDocument Document);
public interface ILocalCalendarStore
{
    Task<IReadOnlyList<LocalCalendar>> ListCalendarsAsync(CancellationToken token = default);
    Task<long> CreateCalendarAsync(string name, string? color = null, CancellationToken token = default);
    Task<IReadOnlyList<StoredCalendarEvent>> ListEventsAsync(long calendarId, int limit = 500, int offset = 0, CancellationToken token = default);
    Task<long> SaveEventAsync(long calendarId, long? eventId, CalendarDocument document, CancellationToken token = default);
    Task DeleteEventAsync(long calendarId, long eventId, CancellationToken token = default);
}
