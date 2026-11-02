using System.Diagnostics;
using App.Core.Calendar;
using Ical.Net;
using Ical.Net.CalendarComponents;
using Duration = NodaTime.Duration;
using Ical.Net.DataTypes;
using Ical.Net.Evaluation;
using Ical.Net.Serialization;
using Ical.Net.Utility;
using NodaTime;
using NodaTime.TimeZones;

namespace App.Calendar;

/// <summary>Single-UID calendar resources, including recurrence exceptions. Imported source remains verbatim.</summary>
public sealed class CalendarDocumentCodec : ICalendarDocumentCodec
{
    private const int MaximumCharacters = 1_048_576;
    public CalendarDocument Read(string raw)
    {
        var calendar = Parse(raw);
        if (calendar.Events.Count is 0 or > 500 || calendar.Events.Any(e => string.IsNullOrWhiteSpace(e.Uid))) throw new ArgumentException("CalendarInvalidDocument");
        var uids = calendar.Events.Select(e => e.Uid).Distinct(StringComparer.Ordinal).ToArray();
        if (uids.Length != 1) throw new ArgumentException("CalendarSingleResourceRequired");
        var master = calendar.Events.FirstOrDefault(e => e.RecurrenceId is null) ?? throw new ArgumentException("CalendarInvalidDocument");
        foreach (var item in calendar.Events)
        {
            if (item.DtStart is null) throw new ArgumentException("CalendarInvalidDocument");
            if (item.DtStart.HasTime && item.DtStart.TzId is { } id) _ = Zone(id);
            if (item.DtEnd?.HasTime == true && item.DtEnd.TzId is { } endId) _ = Zone(endId);
            if (item.RecurrenceRules.Count > 8 || item.RecurrenceRules.Any(r => r.Frequency == FrequencyType.Secondly)) throw new ArgumentException("CalendarEvaluationLimit");
        }
        return new(uids[0]!, raw, master.Summary, master.Location, master.DtStart!.HasTime && master.DtStart.TzId is { } zone ? Zone(zone).Id : null, !master.DtStart.HasTime);
    }
    public CalendarEventDraft ReadDraft(CalendarDocument document, string floatingTimeZoneId)
    {
        var verified = Read(document.Raw); var calendar = Parse(verified.Raw);
        // Editing a whole imported exception set needs a preserving editor, not reconstruction that drops overrides.
        if (calendar.Events.Count != 1) throw new ArgumentException("CalendarExceptionEditUnsupported");
        var master = calendar.Events[0] ?? throw new ArgumentException("CalendarInvalidDocument"); var start = master.DtStart!;
        var zone = Zone(start.TzId ?? floatingTimeZoneId);
        var from = LocalDateTime.FromDateTime(start.Value);
        var until = master.DtEnd is { } end ? LocalDateTime.FromDateTime(end.Value) : verified.AllDay ? from.PlusDays(1) : from.PlusHours(1);
        return new(master.Summary ?? "", master.Location, master.Description, from, until, zone.Id, verified.AllDay, master.RecurrenceRules.FirstOrDefault()?.ToString());
    }
    public CalendarDocument Create(CalendarEventDraft draft, string? uid = null)
    {
        if (string.IsNullOrWhiteSpace(draft.Summary) || draft.End <= draft.Start || draft.AllDay && draft.End.Date <= draft.Start.Date) throw new ArgumentException("CalendarInvalidEvent");
        var zone = Zone(draft.TimeZoneId);
        if (!draft.AllDay) { _ = zone.AtStrictly(draft.Start); _ = zone.AtStrictly(draft.End); }
        var calendar = new Ical.Net.Calendar { ProductId = "-//Byte10//Waraka//EN" };
        CalDateTime Convert(LocalDateTime value) => draft.AllDay ? new(value.Year, value.Month, value.Day) : new(value.ToDateTimeUnspecified(), zone.Id);
        var item = new CalendarEvent { Uid = uid ?? Guid.NewGuid().ToString("N"), Summary = draft.Summary, Location = draft.Location, Description = draft.Description, DtStart = Convert(draft.Start), DtEnd = Convert(draft.End) };
        if (!string.IsNullOrWhiteSpace(draft.Recurrence)) item.RecurrenceRules.Add(new RecurrencePattern(draft.Recurrence));
        calendar.Events.Add(item);
        return Read(new CalendarSerializer().SerializeToString(calendar) ?? throw new ArgumentException("CalendarInvalidDocument"));
    }
    public IReadOnlyList<CalendarInstance> Expand(CalendarDocument document, Instant from, Instant before, string floatingTimeZoneId, CancellationToken token = default)
    {
        if (before <= from || before - from > Duration.FromDays(366)) throw new ArgumentException("CalendarInvalidRange");
        token.ThrowIfCancellationRequested();
        var verified = Read(document.Raw); var calendar = Parse(verified.Raw);
        var master = calendar.Events.First(e => e.RecurrenceId is null);
        var zone = Zone(master.DtStart!.TzId ?? floatingTimeZoneId);
        var floating = master.DtStart.IsFloating;
        var beforeLocal = before.InZone(zone).LocalDateTime;
        var dateBefore = beforeLocal.TimeOfDay == LocalTime.Midnight ? beforeLocal.Date : beforeLocal.Date.PlusDays(1);
        CalDateTime Boundary(Instant value, bool upper = false)
        {
            if (!master.DtStart.HasTime)
            {
                var date = upper ? dateBefore : value.InZone(zone).Date;
                return new(date.Year, date.Month, date.Day);
            }
            return floating ? new(value.InZone(zone).LocalDateTime.ToDateTimeUnspecified(), null) : new(value.ToDateTimeUtc());
        }
        var watch = Stopwatch.StartNew(); var result = new List<CalendarInstance>(); var evaluated = 0;
        foreach (var occurrence in calendar.GetOccurrences<CalendarEvent>(Boundary(from), new EvaluationOptions { MaxUnmatchedIncrementsLimit = 1000 }).TakeWhileBefore(Boundary(before, true)))
        {
            token.ThrowIfCancellationRequested();
            if (++evaluated > 10_000 || watch.Elapsed > TimeSpan.FromSeconds(3)) throw new ArgumentException("CalendarEvaluationLimit");
            var source = (CalendarEvent)occurrence.Source;
            if (string.Equals(source.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase)) continue;
            var start = occurrence.Period.StartTime;
            var end = occurrence.Period.EffectiveEndTime;
            if (!start.HasTime)
            {
                var first = LocalDate.FromDateTime(start.Value); var last = end is null ? first.PlusDays(1) : LocalDate.FromDateTime(end.Value);
                if (first < dateBefore && last > from.InZone(zone).Date) result.Add(new(verified.Uid, source.Summary, source.Location, zone.Id, null, null, first, last));
            }
            else
            {
                Instant At(CalDateTime time) => time.IsFloating ? zone.AtLeniently(LocalDateTime.FromDateTime(time.Value)).ToInstant() : Instant.FromDateTimeUtc(time.AsUtc);
                var first = At(start); var last = end is null ? first : At(end);
                if (first < before && (last > from || last == first && first >= from)) result.Add(new(verified.Uid, source.Summary, source.Location, Zone(start.TzId ?? zone.Id).Id, first, last));
            }
        }
        return result;
    }
    private static DateTimeZone Zone(string id)
    {
        var zone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(id);
        if (zone is not null) return zone;
        if (TzdbDateTimeZoneSource.Default.WindowsMapping.PrimaryMapping.TryGetValue(id, out var iana)) return DateTimeZoneProviders.Tzdb[iana];
        throw new ArgumentException("CalendarUnsupportedTimeZone");
    }
    private static Ical.Net.Calendar Parse(string raw)
    {
        if (raw.Length is 0 or > MaximumCharacters) throw new ArgumentException("CalendarInvalidDocument");
        var depth = 0; var lines = 0;
        using var reader = new StringReader(raw);
        while (reader.ReadLine() is { } line)
        {
            if (++lines > 20_000 || line.Length > 65_536) throw new ArgumentException("CalendarEvaluationLimit");
            if (line.StartsWith("BEGIN:", StringComparison.OrdinalIgnoreCase) && ++depth > 16) throw new ArgumentException("CalendarEvaluationLimit");
            if (line.StartsWith("END:", StringComparison.OrdinalIgnoreCase) && --depth < 0) throw new ArgumentException("CalendarInvalidDocument");
        }
        if (depth != 0) throw new ArgumentException("CalendarInvalidDocument");
        return Ical.Net.Calendar.Load(raw) ?? throw new ArgumentException("CalendarInvalidDocument");
    }
}
