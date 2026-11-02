using NodaTime;

namespace App.Core.Calendar;

public sealed record CalendarDocument(string Uid, string Raw, string? Summary, string? Location, string? TimeZoneId, bool AllDay);
public sealed record CalendarInstance(string Uid, string? Summary, string? Location, string TimeZoneId,
    Instant? Start, Instant? End, LocalDate? StartDate = null, LocalDate? EndDate = null);
public sealed record CalendarEventDraft(string Summary, string? Location, string? Description,
    LocalDateTime Start, LocalDateTime End, string TimeZoneId, bool AllDay = false, string? Recurrence = null);
public interface ICalendarDocumentCodec
{
    CalendarDocument Read(string raw);
    CalendarEventDraft ReadDraft(CalendarDocument document, string floatingTimeZoneId);
    CalendarDocument Create(CalendarEventDraft draft, string? uid = null);
    IReadOnlyList<CalendarInstance> Expand(CalendarDocument document, Instant from, Instant before, string floatingTimeZoneId, CancellationToken token = default);
}
