using NodaTime;

namespace App.Core.Calendar;

public sealed record CalendarDocument(string Uid, string Raw, string? Summary, string? Location, string? TimeZoneId, bool AllDay);
public sealed record CalendarInstance(string Uid, string? Summary, string? Location, string TimeZoneId,
    Instant? Start, Instant? End, LocalDate? StartDate = null, LocalDate? EndDate = null, CalendarRecurrenceIdentity? Recurrence = null);
public sealed record CalendarRecurrenceIdentity(LocalDateTime Value, string? TimeZoneId, bool HasTime);
public sealed record CalendarEventDraft(string Summary, string? Location, string? Description,
    LocalDateTime Start, LocalDateTime End, string TimeZoneId, bool AllDay = false, string? Recurrence = null, int? ReminderMinutes = null, bool HasUnsupportedReminders = false);
public interface ICalendarDocumentCodec
{
    CalendarDocument Read(string raw);
    IReadOnlyList<CalendarDocument> ReadMany(string raw) => [Read(raw)];
    string WriteMany(IReadOnlyList<CalendarDocument> documents) => documents.Count == 1 ? documents[0].Raw : throw new NotSupportedException();
    CalendarDocument Update(CalendarDocument original, CalendarEventDraft draft) => throw new NotSupportedException();
    CalendarEventDraft ReadDraft(CalendarDocument document, string floatingTimeZoneId);
    CalendarEventDraft ReadOccurrenceDraft(CalendarDocument document, CalendarInstance instance, string floatingTimeZoneId) => throw new NotSupportedException();
    CalendarDocument UpdateOccurrence(CalendarDocument original, CalendarInstance instance, CalendarEventDraft? draft) => throw new NotSupportedException();
    bool HasUnsupportedReminders(CalendarDocument document) => false;
    IReadOnlyList<CalendarReminderInstance> Reminders(CalendarDocument document, Instant from, Instant before, string floatingTimeZoneId, CancellationToken token = default) => [];
    CalendarDocument Create(CalendarEventDraft draft, string? uid = null);
    IReadOnlyList<CalendarInstance> Expand(CalendarDocument document, Instant from, Instant before, string floatingTimeZoneId, CancellationToken token = default);
}
