using System.Globalization;
using System.Text;
namespace App.Calendar;
/// <summary>Linear preflight for the supported v1 local-calendar subset, before third-party parsing.</summary>
internal static class CalendarInputLimits
{
    private static readonly HashSet<string> Days = new(["MO", "TU", "WE", "TH", "FR", "SA", "SU"], StringComparer.OrdinalIgnoreCase);
    private static ArgumentException Unsupported() => new("CalendarUnsupportedInput");
    public static void Validate(string raw)
    {
        if (raw.Length is 0 or > 1_048_576) throw Unsupported(); var blocks = new Stack<string>(); var root = false; var lines = 0; var events = 0; var alarms = 0; var rules = 0; var dates = 0; StringBuilder? property = null;
        void Process(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return; var colon = line.IndexOf(':'); if (colon is < 1 or > 1024) throw Unsupported(); var name = line[..colon].Split(';')[0].ToUpperInvariant(); var value = line[(colon + 1)..];
            if (name == "BEGIN")
            {
                value = value.ToUpperInvariant(); if (value == "VCALENDAR") { if (root || blocks.Count != 0) throw Unsupported(); root = true; }
                else if (value == "VEVENT") { if (blocks.Count != 1 || blocks.Peek() != "VCALENDAR" || ++events > 500) throw Unsupported(); rules = alarms = 0; }
                else if (value == "VALARM") { if (blocks.Count != 2 || blocks.Peek() != "VEVENT" || ++alarms > 8) throw Unsupported(); }
                else throw Unsupported();
                blocks.Push(value); return;
            }
            if (name == "END") { if (blocks.Count == 0 || !string.Equals(blocks.Pop(), value, StringComparison.OrdinalIgnoreCase)) throw Unsupported(); return; }
            if (blocks.Count == 0) throw Unsupported();
            if (name == "UID" && value.Length is 0 or > 1024) throw Unsupported();
            if (name == "RRULE") { if (blocks.Peek() != "VEVENT" || ++rules > 1) throw Unsupported(); Rule(value); }
            if (name is "RDATE" or "EXDATE") { dates += value.Count(c => c == ',') + 1; if (value.Length > 8192 || dates > 512) throw Unsupported(); }
        }
        using var reader = new StringReader(raw);
        while (reader.ReadLine() is { } line)
        {
            if (++lines > 20_000 || line.Length > 65_536) throw Unsupported();
            if (line.StartsWith(' ') || line.StartsWith('\t')) { if (property is null || property.Length + line.Length > 65_536) throw Unsupported(); property.Append(line.AsSpan(1)); }
            else { if (property is not null) Process(property.ToString()); property = new(line); }
        }
        if (property is not null) Process(property.ToString()); if (!root || blocks.Count != 0 || events == 0) throw Unsupported();
    }
    private static void Rule(string rule)
    {
        if (rule.Length is 0 or > 2048) throw Unsupported(); var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in rule.Split(';')) { var pair = part.Split('=', 2); if (pair.Length != 2 || !values.TryAdd(pair[0], pair[1])) throw Unsupported(); }
        if (!values.TryGetValue("FREQ", out var frequency) || frequency.ToUpperInvariant() is not ("DAILY" or "WEEKLY" or "MONTHLY" or "YEARLY") || values.ContainsKey("COUNT") && values.ContainsKey("UNTIL")) throw Unsupported();
        foreach (var pair in values)
        {
            var value = pair.Value; var parts = value.Split(',');
            switch (pair.Key.ToUpperInvariant())
            {
                case "FREQ": break;
                case "COUNT": case "INTERVAL": if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number is < 1 or > 10000) throw Unsupported(); break;
                case "UNTIL": if (value.Length is < 8 or > 16 || value.Any(c => !char.IsAsciiDigit(c) && c is not ('T' or 'Z'))) throw Unsupported(); break;
                case "BYMONTH": if (parts.Length > 12 || parts.Any(p => !int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n is < 1 or > 12)) throw Unsupported(); break;
                case "BYMONTHDAY": if (parts.Length > 31 || parts.Any(p => !int.TryParse(p, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) || n == 0 || n is < -31 or > 31)) throw Unsupported(); break;
                case "BYDAY":
                    if (parts.Length > 31) throw Unsupported(); foreach (var day in parts) { if (day.Length is < 2 or > 5 || !Days.Contains(day[^2..])) throw Unsupported(); if (day.Length > 2 && (!int.TryParse(day[..^2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ordinal) || ordinal == 0 || ordinal is < -53 or > 53 || frequency.ToUpperInvariant() is "DAILY" or "WEEKLY")) throw Unsupported(); }
                    break;
                case "WKST": if (!Days.Contains(value)) throw Unsupported(); break;
                default: throw Unsupported();
            }
        }
    }
}
