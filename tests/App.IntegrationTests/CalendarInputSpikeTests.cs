using App.Calendar;
using App.Core.Calendar;
using NodaTime;
namespace App.IntegrationTests;

public sealed class CalendarInputSpikeTests
{
    private readonly CalendarDocumentCodec codec = new();
    [Theory]
    [InlineData("FREQ=SECONDLY")]
    [InlineData("FREQ=MINUTELY")]
    [InlineData("FREQ=HOURLY")]
    [InlineData("FREQ=DAILY;BYSECOND=0,1,2")]
    [InlineData("FREQ=YEARLY;BYSETPOS=-1")]
    [InlineData("FREQ=DAILY;COUNT=2147483647")]
    [InlineData("FREQ=DAILY;INTERVAL=0")]
    [InlineData("FREQ=WEEKLY;BYDAY=2MO")]
    [InlineData("FREQ=DAILY;COUNT=2;UNTIL=20270101T000000Z")]
    [InlineData("FREQ=DAILY;FREQ=YEARLY")]
    public void CombinatorialOrUnsupportedRulesAreRefusedBeforeParsing(string rule)
    {
        var document = codec.Create(new("Fixture", null, null, new(2026, 11, 1, 9, 0), new(2026, 11, 1, 10, 0), "UTC")); Assert.Throws<ArgumentException>(() => codec.Read(document.Raw.Replace("END:VEVENT", "RRULE:" + rule + "\r\nEND:VEVENT", StringComparison.Ordinal)));
    }
    [Theory]
    [InlineData("FREQ=DAILY;COUNT=3")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,WE,FR;COUNT=3")]
    [InlineData("FREQ=MONTHLY;BYDAY=1MO;COUNT=3")]
    [InlineData("FREQ=YEARLY;BYMONTH=11;BYMONTHDAY=1;COUNT=3")]
    public void SupportedRulesStayDeterministic(string rule)
    {
        var document = codec.Create(new("Fixture", null, null, new(2026, 11, 1, 9, 0), new(2026, 11, 1, 10, 0), "America/New_York", Recurrence: rule)); var first = codec.Expand(document, Instant.FromUtc(2026, 11, 1, 0, 0), Instant.FromUtc(2027, 11, 1, 0, 0), "UTC"); Assert.Equal(first, codec.Expand(document, Instant.FromUtc(2026, 11, 1, 0, 0), Instant.FromUtc(2027, 11, 1, 0, 0), "UTC")); Assert.NotEmpty(first);
    }
    [Fact]
    public void CustomZoneBlocksDuplicateMastersAndMalformedNestingAreRefusedWithoutChangingSource()
    {
        var original = codec.Create(new("Fixture", null, null, new(2026, 11, 1, 9, 0), new(2026, 11, 1, 10, 0), "UTC")); var raw = original.Raw;
        Assert.Throws<ArgumentException>(() => codec.Read(raw.Replace("BEGIN:VEVENT", "BEGIN:VTIMEZONE\r\nTZID:UTC\r\nEND:VTIMEZONE\r\nBEGIN:VEVENT", StringComparison.Ordinal)));
        Assert.Throws<ArgumentException>(() => codec.Read(raw.Replace("END:VEVENT", "END:VALARM", StringComparison.Ordinal)));
        var eventText = raw[raw.IndexOf("BEGIN:VEVENT", StringComparison.Ordinal)..raw.IndexOf("END:VCALENDAR", StringComparison.Ordinal)]; Assert.Throws<ArgumentException>(() => codec.Read(raw.Replace("END:VCALENDAR", eventText + "END:VCALENDAR", StringComparison.Ordinal))); Assert.Equal(raw, original.Raw);
    }
    [Fact]
    public void FoldedRulesHaveTheSameLimitsAndLargeExplicitDateSetsAreRefused()
    {
        var document = codec.Create(new("Fixture", null, null, new(2026, 11, 1, 9, 0), new(2026, 11, 1, 10, 0), "UTC", Recurrence: "FREQ=DAILY;COUNT=3")); var folded = codec.Read(document.Raw.Replace("FREQ=DAILY;COUNT=3", "FREQ=DAILY;\r\n COUNT=3", StringComparison.Ordinal)); Assert.Equal(3, codec.Expand(folded, Instant.FromUtc(2026, 11, 1, 0, 0), Instant.FromUtc(2026, 11, 5, 0, 0), "UTC").Count);
        var dates = string.Join(',', Enumerable.Repeat("20261101T090000Z", 513)); Assert.Throws<ArgumentException>(() => codec.Read(document.Raw.Replace("END:VEVENT", "EXDATE:" + dates + "\r\nEND:VEVENT", StringComparison.Ordinal)));
    }
}
