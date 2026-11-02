using App.Calendar;
using App.Core.Calendar;
using NodaTime;

namespace App.IntegrationTests;

public sealed class CalendarDocumentTests
{
    private readonly CalendarDocumentCodec codec = new();
    private static Instant Utc(int year, int month, int day) => Instant.FromUtc(year, month, day, 0, 0);
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OccurrenceEditsAndCancellationKeepStableIdentityAndOtherDates(bool allDay)
    {
        var original = codec.Create(new("Series", null, null, new(2026, 11, 1, 9, 0), new(2026, 11, 2, 9, 0), "America/New_York", allDay, "FREQ=DAILY;COUNT=3"), "series");
        var occurrences = codec.Expand(original, Utc(2026, 11, 1), Utc(2026, 11, 6), "UTC"); Assert.Equal(3, occurrences.Count); var target = occurrences[1]; Assert.NotNull(target.Recurrence);
        var draft = codec.ReadOccurrenceDraft(original, target, "UTC"); var moved = codec.UpdateOccurrence(original, target, draft with { Summary = "Moved", Start = draft.Start.PlusHours(allDay ? 24 : 2), End = draft.End.PlusHours(allDay ? 24 : 2) });
        var changed = codec.Expand(moved, Utc(2026, 11, 1), Utc(2026, 11, 7), "UTC"); Assert.True(changed.Count == 3, moved.Raw + "\n" + string.Join("\n", changed)); var item = changed.Single(i => i.Summary == "Moved"); Assert.Equal(target.Recurrence, item.Recurrence);
        var again = codec.UpdateOccurrence(moved, item, codec.ReadOccurrenceDraft(moved, item, "UTC") with { Summary = "Changed again" }); Assert.Equal(3, codec.Expand(again, Utc(2026, 11, 1), Utc(2026, 11, 7), "UTC").Count);
        var cancelled = codec.UpdateOccurrence(again, codec.Expand(again, Utc(2026, 11, 1), Utc(2026, 11, 7), "UTC").Single(i => i.Summary == "Changed again"), null); Assert.Equal(2, codec.Expand(cancelled, Utc(2026, 11, 1), Utc(2026, 11, 7), "UTC").Count); Assert.Contains("RECURRENCE-ID", cancelled.Raw); Assert.Contains("CANCELLED", cancelled.Raw);
    }
    [Fact]
    public void MultiSeriesTransferKeepsExceptionsAndUnknownEventProperties()
    {
        var first = codec.Create(new("One", null, null, new(2026, 11, 1, 9, 0), new(2026, 11, 1, 10, 0), "UTC", Recurrence: "FREQ=DAILY;COUNT=2"), "one");
        first = codec.Read(first.Raw.Replace("SUMMARY:One", "SUMMARY:One\r\nX-PRIVATE-FIXTURE:kept", StringComparison.Ordinal));
        var second = codec.Create(new("Two", null, null, new(2026, 11, 2, 0, 0), new(2026, 11, 3, 0, 0), "Africa/Nairobi", true), "two");
        var exported = codec.WriteMany([first, second]); var imported = codec.ReadMany(exported); Assert.Equal(2, imported.Count); Assert.Contains("X-PRIVATE-FIXTURE:kept", imported.Single(d => d.Uid == "one").Raw); Assert.Equal(2, codec.Expand(imported.Single(d => d.Uid == "one"), Utc(2026, 11, 1), Utc(2026, 11, 4), "UTC").Count); Assert.Equal(first.Raw, codec.WriteMany([first]));
        Assert.Throws<ArgumentException>(() => codec.WriteMany([first, first])); Assert.Throws<ArgumentException>(() => codec.ReadMany("BEGIN:VCALENDAR\r\nBEGIN:VTODO\r\nUID:task\r\nEND:VTODO\r\nEND:VCALENDAR\r\n"));
    }
    [Fact]
    public void EditingAnImportedSeriesPreservesUnknownPropertiesAndInertAlarms()
    {
        var document = codec.Create(new("One", null, null, new(2026, 11, 1, 9, 0), new(2026, 11, 1, 10, 0), "UTC"), "one");
        var raw = document.Raw.Replace("END:VEVENT", "X-PRIVATE-FIXTURE:kept\r\nATTENDEE:mailto:friend@example.test\r\nBEGIN:VALARM\r\nACTION:DISPLAY\r\nTRIGGER:-PT15M\r\nDESCRIPTION:Reminder\r\nEND:VALARM\r\nEND:VEVENT", StringComparison.Ordinal);
        var original = codec.Read(raw); var edited = codec.Update(original, codec.ReadDraft(original, "UTC") with { Summary = "Changed" }); Assert.Equal("one", edited.Uid); Assert.Contains("X-PRIVATE-FIXTURE:kept", edited.Raw); Assert.Contains("ATTENDEE", edited.Raw); Assert.Contains("VALARM", edited.Raw); Assert.Equal("Changed", edited.Summary);
    }
    [Fact]
    public void EditorDraftPreservesMasterWallTimeAndRecurrence()
    {
        var input = new CalendarEventDraft("Weekly", "Here", "Notes", new(2026, 11, 2, 9, 0), new(2026, 11, 2, 10, 0), "Africa/Nairobi", Recurrence: "FREQ=WEEKLY;COUNT=3");
        var saved = codec.Create(input, "stable"); var draft = codec.ReadDraft(saved, "UTC"); Assert.Equal(input.Start, draft.Start); Assert.Equal(input.End, draft.End); Assert.Equal(input.TimeZoneId, draft.TimeZoneId); Assert.Contains("WEEKLY", draft.Recurrence);
        var replaced = codec.Create(draft with { Summary = "Changed" }, saved.Uid); Assert.Equal("stable", replaced.Uid); Assert.Equal(3, codec.Expand(replaced, Utc(2026, 11, 1), Utc(2026, 11, 30), "UTC").Count);
    }
    [Fact]
    public void WeeklyRecurrenceKeepsLocalWallTimeAcrossDaylightSaving()
    {
        var document = codec.Create(new("Weekly fixture", null, null, new(2026, 3, 1, 9, 0), new(2026, 3, 1, 9, 30), "America/New_York", Recurrence: "FREQ=WEEKLY;COUNT=3"));
        var occurrences = codec.Expand(document, Utc(2026, 3, 1), Utc(2026, 3, 22), "UTC");
        Assert.Equal(3, occurrences.Count);
        Assert.Equal(14, occurrences[0].Start!.Value.InUtc().Hour);
        Assert.Equal(13, occurrences[1].Start!.Value.InUtc().Hour);
        Assert.All(occurrences, item => Assert.Equal(9, item.Start!.Value.InZone(DateTimeZoneProviders.Tzdb["America/New_York"]).Hour));
    }
    [Fact]
    public void AllDayDatesStayDatesInsteadOfFabricatedInstants()
    {
        var document = codec.Create(new("All day", null, null, new(2026, 11, 1, 0, 0), new(2026, 11, 3, 0, 0), "Pacific/Auckland", true));
        var occurrence = Assert.Single(codec.Expand(document, Utc(2026, 10, 31), Utc(2026, 11, 5), "America/Denver"));
        Assert.Null(occurrence.Start); Assert.Null(occurrence.End);
        Assert.Equal(new LocalDate(2026, 11, 1), occurrence.StartDate); Assert.Equal(new LocalDate(2026, 11, 3), occurrence.EndDate);
    }
    [Fact]
    public void AllDayEventOverlapsAPartialDayRange()
    {
        var document = codec.Create(new("All day", null, null, new(2026, 11, 2, 0, 0), new(2026, 11, 3, 0, 0), "UTC", true));
        Assert.Single(codec.Expand(document, Instant.FromUtc(2026, 11, 2, 12, 0), Instant.FromUtc(2026, 11, 2, 18, 0), "UTC"));
        Assert.Empty(codec.Expand(document, Utc(2026, 11, 1), Utc(2026, 11, 2), "UTC"));
    }
    [Fact]
    public void ExceptionsAndUnknownPropertiesSurviveVerbatimImport()
    {
        var raw = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Byte10//Fixture//EN\r\nX-FIXTURE-PROPERTY:preserved\r\nBEGIN:VEVENT\r\nUID:fixture\r\nDTSTAMP:20261030T120000Z\r\nDTSTART:20261101T090000Z\r\nDTEND:20261101T100000Z\r\nRRULE:FREQ=DAILY;COUNT=3\r\nEXDATE:20261102T090000Z\r\nSUMMARY:Original\r\nEND:VEVENT\r\nBEGIN:VEVENT\r\nUID:fixture\r\nRECURRENCE-ID:20261103T090000Z\r\nDTSTART:20261103T110000Z\r\nDTEND:20261103T120000Z\r\nSUMMARY:Moved\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var document = codec.Read(raw); Assert.Equal(raw, document.Raw);
        var occurrences = codec.Expand(document, Utc(2026, 11, 1), Utc(2026, 11, 5), "UTC");
        Assert.Equal(2, occurrences.Count); Assert.Equal("Moved", occurrences[1].Summary); Assert.Equal(11, occurrences[1].Start!.Value.InUtc().Hour);
    }
    [Fact]
    public void FloatingEventsUseExplicitViewerZoneAndWindowsZonesMapToIana()
    {
        var raw = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Byte10//Fixture//EN\r\nBEGIN:VEVENT\r\nUID:floating\r\nDTSTART:20261101T090000\r\nDTEND:20261101T100000\r\nSUMMARY:Floating\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var occurrence = Assert.Single(codec.Expand(codec.Read(raw), Utc(2026, 11, 1), Utc(2026, 11, 2), "Africa/Nairobi"));
        Assert.Equal(6, occurrence.Start!.Value.InUtc().Hour);
        var windows = codec.Read(raw.Replace("DTSTART:", "DTSTART;TZID=Eastern Standard Time:", StringComparison.Ordinal).Replace("DTEND:", "DTEND;TZID=Eastern Standard Time:", StringComparison.Ordinal));
        Assert.Equal("America/New_York", windows.TimeZoneId);
    }
    [Fact]
    public void NonexistentOrAmbiguousNewEventTimesRequireCorrection()
    {
        Assert.Throws<SkippedTimeException>(() => codec.Create(new("Gap", null, null, new(2026, 3, 8, 2, 30), new(2026, 3, 8, 3, 30), "America/New_York")));
        Assert.Throws<AmbiguousTimeException>(() => codec.Create(new("Overlap", null, null, new(2026, 11, 1, 1, 30), new(2026, 11, 1, 2, 30), "America/New_York")));
    }
    [Fact]
    public void ExpansionRejectsOversizedRangesAndHonorsCancellation()
    {
        var document = codec.Create(new("Fixture", null, null, new(2026, 1, 1, 9, 0), new(2026, 1, 1, 10, 0), "UTC", Recurrence: "FREQ=DAILY"));
        Assert.Throws<ArgumentException>(() => codec.Expand(document, Utc(2026, 1, 1), Utc(2028, 1, 1), "UTC"));
        using var stop = new CancellationTokenSource(); stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => codec.Expand(document, Utc(2026, 1, 1), Utc(2026, 2, 1), "UTC", stop.Token));
        Assert.Throws<ArgumentException>(() => codec.Read(new string('x', 1_048_577)));
        Assert.Throws<ArgumentException>(() => codec.Read(string.Concat(Enumerable.Repeat("BEGIN:VCALENDAR\r\n", 17))));
    }
}
