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
        var master = calendar.Events.FirstOrDefault(e => e.RecurrenceIdentifier is null) ?? throw new ArgumentException("CalendarInvalidDocument");
        foreach (var item in calendar.Events)
        {
            if (item.DtStart is null) throw new ArgumentException("CalendarInvalidDocument");
            if (item.DtStart.HasTime && item.DtStart.TzId is { } id) _ = Zone(id);
            if (item.DtEnd?.HasTime == true && item.DtEnd.TzId is { } endId) _ = Zone(endId);
            if (item.RecurrenceRules.Count > 8 || item.RecurrenceRules.Any(r => r.Frequency == FrequencyType.Secondly)) throw new ArgumentException("CalendarEvaluationLimit");
        }
        return new(uids[0]!, raw, master.Summary, master.Location, master.DtStart!.HasTime && master.DtStart.TzId is { } zone ? Zone(zone).Id : null, !master.DtStart.HasTime);
    }
    public IReadOnlyList<CalendarDocument> ReadMany(string raw)
    {
        var calendar = Parse(raw); if (calendar.Events.Count is 0 or > 500 || calendar.Todos.Count > 0 || calendar.Journals.Count > 0 || calendar.FreeBusy.Count > 0) throw new ArgumentException("CalendarInvalidDocument");
        var groups = calendar.Events.Select(e => e.Uid).Distinct(StringComparer.Ordinal).ToArray(); if (groups.Length > 100 || groups.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("CalendarInvalidDocument");
        var result = new List<CalendarDocument>(); long characters = 0; var watch = Stopwatch.StartNew(); foreach (var uid in groups)
        {
            var resource = Parse(raw); foreach (var item in resource.Events.Where(e => e.Uid != uid).ToArray()) resource.Events.Remove(item);
            var document = Read(Serialize(resource)); characters += document.Raw.Length; if (characters > 8_388_608 || watch.Elapsed > TimeSpan.FromSeconds(5)) throw new ArgumentException("CalendarEvaluationLimit"); result.Add(document);
        }
        return result;
    }
    private static string Serialize(Ical.Net.Calendar calendar) => new CalendarSerializer().SerializeToString(calendar) ?? throw new ArgumentException("CalendarInvalidDocument");
    public string WriteMany(IReadOnlyList<CalendarDocument> documents)
    {
        if (documents.Count is 0 or > 100 || documents.Sum(d => (long)d.Raw.Length) > 8_388_608) throw new ArgumentException("CalendarEvaluationLimit");
        if (documents.Count == 1) return Read(documents[0].Raw).Raw;
        var calendar = new Ical.Net.Calendar { ProductId = "-//Byte10//Waraka//EN" }; var uids = new HashSet<string>(StringComparer.Ordinal); var zones = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var document in documents)
        {
            var verified = Read(document.Raw); if (!uids.Add(verified.Uid)) throw new ArgumentException("CalendarInvalidDocument"); var source = Parse(verified.Raw);
            foreach (var tz in source.TimeZones.ToArray())
            {
                var wrapper = new Ical.Net.Calendar(); wrapper.TimeZones.Add(tz); var serialized = Serialize(wrapper);
                var id = tz.TzId ?? throw new ArgumentException("CalendarUnsupportedTimeZone"); if (zones.TryGetValue(id, out var previous)) { if (previous != serialized) throw new ArgumentException("CalendarUnsupportedTimeZone"); } else { zones.Add(id, serialized); calendar.TimeZones.Add(tz); }
            }
            foreach (var item in source.Events.ToArray()) calendar.Events.Add(item);
        }
        var result = Serialize(calendar); if (result.Length > 1_048_576) throw new ArgumentException("CalendarEvaluationLimit"); return result;
    }
    public CalendarDocument Update(CalendarDocument original, CalendarEventDraft draft)
    {
        // Validate editor fields through the same creation boundary, then replace only owned fields.
        var changed = Parse(Create(draft, original.Uid).Raw).Events[0] ?? throw new ArgumentException("CalendarInvalidDocument"); var calendar = Parse(Read(original.Raw).Raw);
        if (calendar.Events.Count != 1) throw new ArgumentException("CalendarExceptionEditUnsupported"); var item = calendar.Events[0] ?? throw new ArgumentException("CalendarInvalidDocument");
        item.Summary = changed.Summary; item.Location = changed.Location; item.Description = changed.Description; item.Properties.Remove("DURATION"); item.DtStart = changed.DtStart; item.DtEnd = changed.DtEnd; item.RecurrenceRules = changed.RecurrenceRules;
        if (ReminderLead(item) != draft.ReminderMinutes) { if (item.Alarms.Count > 0 && ReminderLead(item) is null) throw new ArgumentException("CalendarUnsupportedReminder"); item.Alarms.Clear(); foreach (var alarm in changed.Alarms.ToArray()) item.Alarms.Add(alarm); }
        return Read(Serialize(calendar));
    }
    private static CalDateTime RecurrenceDate(CalendarRecurrenceIdentity key) => key.HasTime ? new(key.Value.ToDateTimeUnspecified(), key.TimeZoneId) : new(key.Value.Year, key.Value.Month, key.Value.Day);
    private static bool MatchesIdentity(CalendarEvent item, CalDateTime identity) => item.RecurrenceIdentifier?.StartTime.Equals(identity) == true;
    public CalendarEventDraft ReadOccurrenceDraft(CalendarDocument document, CalendarInstance instance, string floatingTimeZoneId)
    {
        if (instance.Uid != document.Uid) throw new ArgumentException("CalendarInvalidEvent");
        if (instance.Recurrence is null) return ReadDraft(document, floatingTimeZoneId);
        var calendar = Parse(Read(document.Raw).Raw); var key = RecurrenceDate(instance.Recurrence); var source = calendar.Events.FirstOrDefault(e => MatchesIdentity(e, key)) ?? calendar.Events.First(e => e.RecurrenceIdentifier is null);
        if (calendar.Events.Any(e => e.RecurrenceIdentifier is { } r && r.Range != RecurrenceRange.ThisInstance)) throw new ArgumentException("CalendarExceptionEditUnsupported");
        var zone = Zone(instance.TimeZoneId); var from = instance.Start is { } start ? start.InZone(zone).LocalDateTime : instance.StartDate!.Value.AtMidnight(); var until = instance.End is { } end ? end.InZone(zone).LocalDateTime : instance.EndDate!.Value.AtMidnight();
        return new(instance.Summary ?? "", instance.Location, source.Description, from, until, zone.Id, instance.StartDate is not null, ReminderMinutes: ReminderLead(source), HasUnsupportedReminders: source.Alarms.Count > 0 && ReminderLead(source) is null);
    }
    public CalendarDocument UpdateOccurrence(CalendarDocument original, CalendarInstance instance, CalendarEventDraft? draft)
    {
        if (instance.Uid != original.Uid) throw new ArgumentException("CalendarInvalidEvent");
        if (instance.Recurrence is null) return draft is null ? throw new ArgumentException("CalendarInvalidEvent") : Update(original, draft);
        var calendar = Parse(Read(original.Raw).Raw); if (calendar.Events.Any(e => e.RecurrenceIdentifier is { } r && r.Range != RecurrenceRange.ThisInstance)) throw new ArgumentException("CalendarExceptionEditUnsupported");
        var key = RecurrenceDate(instance.Recurrence); var existing = calendar.Events.FirstOrDefault(e => MatchesIdentity(e, key));
        var item = existing ?? Parse(original.Raw).Events.First(e => e.RecurrenceIdentifier is null);
        foreach (var property in new[] { "RRULE", "RDATE", "EXDATE", "EXRULE" }) item.Properties.Remove(property);
        item.RecurrenceIdentifier = new(key, RecurrenceRange.ThisInstance);
        var fields = draft ?? ReadOccurrenceDraft(original, instance, instance.TimeZoneId);
        if (fields.AllDay != !instance.Recurrence.HasTime || fields.Recurrence is not null) throw new ArgumentException("CalendarInvalidEvent");
        var changed = Parse(Create(fields, original.Uid).Raw).Events[0] ?? throw new ArgumentException("CalendarInvalidEvent");
        item.Properties.Remove("DURATION"); item.DtStart = changed.DtStart; item.DtEnd = changed.DtEnd; item.Summary = changed.Summary; item.Location = changed.Location; item.Description = changed.Description; item.Status = draft is null ? "CANCELLED" : null;
        if (draft is not null && ReminderLead(item) != draft.ReminderMinutes) { if (item.Alarms.Count > 0 && ReminderLead(item) is null) throw new ArgumentException("CalendarUnsupportedReminder"); item.Alarms.Clear(); foreach (var alarm in changed.Alarms.ToArray()) item.Alarms.Add(alarm); }
        if (existing is null) calendar.Events.Add(item); return Read(Serialize(calendar));
    }
    private static int? ReminderLead(CalendarEvent source)
    {
        if (source.Alarms.Count != 1) return null; var alarm = source.Alarms[0] ?? throw new ArgumentException("CalendarInvalidDocument");
        if (!string.Equals(alarm.Action, "DISPLAY", StringComparison.OrdinalIgnoreCase) || alarm.Repeat != 0 || alarm.Trigger is not { IsRelative: true, Duration: { } duration } trigger || !string.Equals(trigger.Related, "START", StringComparison.OrdinalIgnoreCase)) return null;
        if (duration.Weeks is not null || duration.Days is not null) return null;
        var seconds = (duration.Weeks ?? 0) * 604800L + (duration.Days ?? 0) * 86400L + (duration.Hours ?? 0) * 3600L + (duration.Minutes ?? 0) * 60L + (duration.Seconds ?? 0);
        return seconds <= 0 && seconds >= -604800 && seconds % 60 == 0 ? (int)(-seconds / 60) : null;
    }
    public bool HasUnsupportedReminders(CalendarDocument document) => Parse(Read(document.Raw).Raw).Events.Any(e => e.Alarms.Count > 0 && ReminderLead(e) is null);
    public IReadOnlyList<CalendarReminderInstance> Reminders(CalendarDocument document, Instant from, Instant before, string floatingTimeZoneId, CancellationToken token = default)
    {
        if (before <= from || before - from > Duration.FromDays(30)) throw new ArgumentException("CalendarInvalidRange"); var calendar = Parse(Read(document.Raw).Raw); var master = calendar.Events.First(e => e.RecurrenceIdentifier is null); var result = new List<CalendarReminderInstance>();
        foreach (var instance in Expand(document, from, before + Duration.FromDays(7), floatingTimeZoneId, token))
        {
            token.ThrowIfCancellationRequested(); var source = instance.Recurrence is { } identity ? calendar.Events.FirstOrDefault(e => MatchesIdentity(e, RecurrenceDate(identity))) ?? master : master;
            if (ReminderLead(source) is not { } minutes) continue;
            var start = instance.Start ?? instance.StartDate!.Value.AtStartOfDayInZone(Zone(instance.TimeZoneId)).ToInstant(); var due = start - Duration.FromMinutes(minutes); if (due < from || due >= before) continue;
            var key = instance.Recurrence is { } recurrence ? $"{recurrence.Value.ToString("uuuu-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)}|{recurrence.TimeZoneId}|{recurrence.HasTime}|{minutes}" : $"single|{minutes}";
            if (result.Count >= 1000) throw new ArgumentException("CalendarEvaluationLimit"); result.Add(new(key, due, instance));
        }
        return result;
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
        return new(master.Summary ?? "", master.Location, master.Description, from, until, zone.Id, verified.AllDay, master.RecurrenceRules.FirstOrDefault()?.ToString(), ReminderLead(master), master.Alarms.Count > 0 && ReminderLead(master) is null);
    }
    public CalendarDocument Create(CalendarEventDraft draft, string? uid = null)
    {
        if (draft.ReminderMinutes is < 0 or > 10080) throw new ArgumentException("CalendarInvalidEvent");
        if (string.IsNullOrWhiteSpace(draft.Summary) || draft.End <= draft.Start || draft.AllDay && draft.End.Date <= draft.Start.Date) throw new ArgumentException("CalendarInvalidEvent");
        var zone = Zone(draft.TimeZoneId);
        if (!draft.AllDay) { _ = zone.AtStrictly(draft.Start); _ = zone.AtStrictly(draft.End); }
        var calendar = new Ical.Net.Calendar { ProductId = "-//Byte10//Waraka//EN" };
        CalDateTime Convert(LocalDateTime value) => draft.AllDay ? new(value.Year, value.Month, value.Day) : new(value.ToDateTimeUnspecified(), zone.Id);
        var item = new CalendarEvent { Uid = uid ?? Guid.NewGuid().ToString("N"), Summary = draft.Summary, Location = draft.Location, Description = draft.Description, DtStart = Convert(draft.Start), DtEnd = Convert(draft.End) };
        if (!string.IsNullOrWhiteSpace(draft.Recurrence)) item.RecurrenceRules.Add(new RecurrencePattern(draft.Recurrence));
        if (draft.ReminderMinutes is { } lead) item.Alarms.Add(new Alarm { Action = "DISPLAY", Description = draft.Summary, Trigger = new Trigger(Ical.Net.DataTypes.Duration.FromMinutes(-lead)) });
        calendar.Events.Add(item);
        return Read(new CalendarSerializer().SerializeToString(calendar) ?? throw new ArgumentException("CalendarInvalidDocument"));
    }
    public IReadOnlyList<CalendarInstance> Expand(CalendarDocument document, Instant from, Instant before, string floatingTimeZoneId, CancellationToken token = default)
    {
        if (before <= from || before - from > Duration.FromDays(366)) throw new ArgumentException("CalendarInvalidRange");
        token.ThrowIfCancellationRequested();
        var verified = Read(document.Raw); var calendar = Parse(verified.Raw);
        var master = calendar.Events.First(e => e.RecurrenceIdentifier is null);
        var zone = Zone(master.DtStart!.TzId ?? floatingTimeZoneId);
        var overrides = calendar.Events.Where(e => e.RecurrenceIdentifier is not null).ToArray();
        var separateOverrides = overrides.Length > 0 && overrides.All(e => e.RecurrenceIdentifier!.Range == RecurrenceRange.ThisInstance);
        var evaluationCalendar = calendar;
        if (separateOverrides) { evaluationCalendar = new Ical.Net.Calendar(); evaluationCalendar.Events.Add(master); foreach (var tz in calendar.TimeZones.ToArray()) evaluationCalendar.TimeZones.Add(tz); foreach (var item in overrides) master.ExceptionDates.Add(item.RecurrenceIdentifier!.StartTime); }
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
        foreach (var occurrence in evaluationCalendar.GetOccurrences<CalendarEvent>(Boundary(from), new EvaluationOptions { MaxUnmatchedIncrementsLimit = 1000 }).TakeWhileBefore(Boundary(before, true)))
        {
            token.ThrowIfCancellationRequested();
            if (++evaluated > 10_000 || watch.Elapsed > TimeSpan.FromSeconds(3)) throw new ArgumentException("CalendarEvaluationLimit");
            var source = (CalendarEvent)occurrence.Source;
            if (string.Equals(source.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase)) continue;
            var start = occurrence.Period.StartTime;
            var recurring = master.RecurrenceRules.Count > 0 || calendar.Events.Count > 1 || master.RecurrenceDates.GetAllDates().Any() || master.RecurrenceDates.GetAllPeriods().Any();
            var original = source.RecurrenceIdentifier?.StartTime ?? start;
            var identity = recurring ? new CalendarRecurrenceIdentity(LocalDateTime.FromDateTime(original.Value), original.TzId, original.HasTime) : null;
            var end = occurrence.Period.EffectiveEndTime;
            if (!start.HasTime)
            {
                var first = LocalDate.FromDateTime(start.Value); var last = end is null ? first.PlusDays(1) : LocalDate.FromDateTime(end.Value);
                if (first < dateBefore && last > from.InZone(zone).Date) result.Add(new(verified.Uid, source.Summary, source.Location, zone.Id, null, null, first, last, identity));
            }
            else
            {
                Instant At(CalDateTime time) => time.IsFloating ? zone.AtLeniently(LocalDateTime.FromDateTime(time.Value)).ToInstant() : Instant.FromDateTimeUtc(time.AsUtc);
                var first = At(start); var last = end is null ? first : At(end);
                if (first < before && (last > from || last == first && first >= from)) result.Add(new(verified.Uid, source.Summary, source.Location, Zone(start.TzId ?? zone.Id).Id, first, last, Recurrence: identity));
            }
        }
        if (separateOverrides)
        {
            foreach (var item in overrides)
            {
                token.ThrowIfCancellationRequested(); if (watch.Elapsed > TimeSpan.FromSeconds(3)) throw new ArgumentException("CalendarEvaluationLimit"); if (string.Equals(item.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase)) continue;
                var key = item.RecurrenceIdentifier!.StartTime; var identity = new CalendarRecurrenceIdentity(LocalDateTime.FromDateTime(key.Value), key.TzId, key.HasTime);
                item.RecurrenceIdentifier = null; item.RecurrenceRules.Clear(); item.RecurrenceDates.Clear(); item.ExceptionDates.Clear();
                var resource = new Ical.Net.Calendar(); resource.Events.Add(item);
                foreach (var instance in Expand(Read(Serialize(resource)), from, before, zone.Id, token)) { if (result.Count >= 10_000) throw new ArgumentException("CalendarEvaluationLimit"); result.Add(instance with { Recurrence = identity }); }
            }
        }
        return result.OrderBy(i => i.StartDate ?? i.Start!.Value.InZone(zone).Date).ThenBy(i => i.Start).ToArray();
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
