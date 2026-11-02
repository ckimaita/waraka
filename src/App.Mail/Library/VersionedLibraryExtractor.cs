using App.Core.Library;
using App.Core.Calendar;
using App.Core.Mail;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using NodaTime;
using NodaTime.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace App.Mail.Library;

public static class LibraryMessageParser
{
    public static ParsedLibraryMessage Prepare(ParsedLibraryMessage input, string? originalHtml, IHtmlDocumentPolicy sanitizer, bool captureStructured = true)
    {
        if (input.Text.Length > 1_048_576 || originalHtml?.Length > 1_048_576 || originalHtml?.Count(c => c == '<') > 10000) throw new ExtractionLimitException();
        if (originalHtml is null) return input;
        using var original = new HtmlParser().ParseDocument(originalHtml); var structured = input.StructuredData.ToList(); var index = 0; var characters = structured.Sum(s => s.Content.Length);
        foreach (var element in original.QuerySelectorAll("script[type='application/ld+json']").Where(_ => captureStructured)) { var content = element.TextContent; characters += content.Length; if (structured.Count >= 32 || characters > 262144) throw new ExtractionLimitException(); structured.Add(new("jsonld", content, "jsonld:" + index++)); }
        foreach (var item in original.QuerySelectorAll("[itemscope][itemtype]").Where(_ => captureStructured))
        {
            var type = item.GetAttribute("itemtype"); if (type is null || !type.StartsWith("https://schema.org/", StringComparison.OrdinalIgnoreCase) && !type.StartsWith("http://schema.org/", StringComparison.OrdinalIgnoreCase)) continue;
            var values = new Dictionary<string, object?> { { "@context", "https://schema.org" }, { "@type", type } };
            foreach (var field in item.QuerySelectorAll("[itemprop]")) { var name = field.GetAttribute("itemprop"); if (name is null || name.Length > 64 || field.HasAttribute("itemscope")) continue; var parent = field.ParentElement; while (parent is not null && parent != item && !parent.HasAttribute("itemscope")) parent = parent.ParentElement; if (parent != item) continue; var value = field.GetAttribute("content") ?? field.GetAttribute("datetime") ?? field.GetAttribute("href") ?? field.TextContent; if (value.Length <= 4096) values.TryAdd(name, value); }
            var content = JsonSerializer.Serialize(values); characters += content.Length; if (structured.Count >= 32 || characters > 262144) throw new ExtractionLimitException(); structured.Add(new("jsonld", content, "microdata:" + index++));
        }
        var clean = sanitizer.Sanitize(originalHtml, false) ?? throw new ExtractionLimitException(); using var document = new HtmlParser().ParseDocument(clean);
        return input with { Text = string.IsNullOrWhiteSpace(input.Text) ? document.Body?.TextContent ?? "" : input.Text, SanitizedHtml = clean, StructuredData = structured, DocumentCulture = input.DocumentCulture ?? original.DocumentElement?.GetAttribute("lang"), TextDerivedFromHtml = string.IsNullOrWhiteSpace(input.Text) };
    }
}
public sealed class VersionedLibraryExtractor(ICalendarDocumentCodec calendar) : IExtractor
{
    public string Id => "waraka.library"; public int Version => 10000 + RuleSet.Version;
    private static Regex Pattern(string value) => new(value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(250));
    private static readonly HashSet<string> KnownCurrencies = CurrencyCodes();
    private static HashSet<string> CurrencyCodes() { var codes = new HashSet<string>(["USD", "EUR", "KES", "GBP", "CAD", "AUD", "JPY", "CHF"], StringComparer.OrdinalIgnoreCase); foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures)) { try { var code = new RegionInfo(culture.Name).ISOCurrencySymbol; if (code.Length == 3 && code != "XXX" && code != "XTS") codes.Add(code); } catch (ArgumentException) { } } return codes; }
    private static readonly Regex Links = Pattern("(?:https?://|mailto:)[^\\s<>\"']+");
    private static readonly Regex Unsubscribe = Pattern("unsubscribe|désabonner|cancelar suscripción|jiondoe");
    private sealed record TrackingRule(string Id, string Name, string Domain, string Context, string Pattern, string UrlPrefix);
    private sealed record TrackingRuleSet(int Version, IReadOnlyList<TrackingRule> Rules);
    private static readonly (int Version, IReadOnlyList<(TrackingRule Data, Regex Pattern)> Rules) RuleSet = LoadRules();
    private static (int Version, IReadOnlyList<(TrackingRule Data, Regex Pattern)> Rules) LoadRules()
    {
        var assembly = typeof(VersionedLibraryExtractor).Assembly; var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith(".tracking-rules.json", StringComparison.Ordinal)); using var stream = assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException("LibraryRulesUnavailable"); var source = JsonSerializer.Deserialize<TrackingRuleSet>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidOperationException("LibraryRulesUnavailable");
        if (source.Version is < 1 or > 9999 || source.Rules.Count is 0 or > 32 || source.Rules.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != source.Rules.Count) throw new InvalidOperationException("LibraryRulesUnavailable");
        foreach (var rule in source.Rules) if (rule.Id.Length is 0 or > 32 || rule.Pattern.Length > 256 || !Uri.TryCreate(rule.UrlPrefix, UriKind.Absolute, out var uri) || uri.Scheme != "https" || !(uri.Host.Equals(rule.Domain, StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith("." + rule.Domain, StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("LibraryRulesUnavailable");
        return (source.Version, source.Rules.Select(r => (r, Pattern(r.Pattern))).ToArray());
    }

    private static readonly Regex Codes = Pattern("(?:verification code|security code|one[- ]time (?:code|password)|login code|sign[- ]in code|authentication code|code de vérification|código de verificación|msimbo wa uthibitishaji|passcode|otp|your code|code)[\\s:=-]{0,12}(?:(?:is|est|es|ni)[\\s:=-]+)?(?<value>[A-Z0-9]{4,8})\\b");
    private static readonly Regex ReceiptWord = Pattern("\\b(receipt|invoice|facture|reçu|recibo|factura|risiti)\\b");
    private static readonly Regex Total = Pattern("(?m)^\\s*(?:total|amount paid|montant total|importe total|jumla)\\s*[:=-]?\\s*(?<currency>[A-Z]{3})?\\s*(?<amount>[0-9][0-9.,\\u00A0\\u202F ]{0,30})\\s*(?<suffix>[A-Z]{3})?\\s*$");
    private static readonly Regex ExcludeCode = Pattern("\\b(tracking|order|invoice|postal|zip|booking|confirmation)\\b");
    private static string Key(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string? Clean(string? value, int maximum = 512)
    {
        if (string.IsNullOrWhiteSpace(value)) return null; var clean = new string(value.Where(c => !char.IsControl(c) || c == '\n').ToArray()).Trim(); return clean[..Math.Min(clean.Length, maximum)];
    }
    public ExtractionBatch Extract(ParsedLibraryMessage message, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested(); var watch = System.Diagnostics.Stopwatch.StartNew();
        if (message.Text.Length > 1_048_576 || message.SanitizedHtml.Length > 1_048_576 || message.Subject?.Length > 4096 || message.StructuredData.Count > 32 || message.StructuredData.Sum(s => (long)s.Content.Length) > 262144) throw new ExtractionLimitException();
        var items = new Dictionary<(LibraryKind, string), ExtractedLibraryItem>(); var notices = new HashSet<string>(StringComparer.Ordinal);
        void Add(LibraryKind kind, string key, LibraryPayload payload, double confidence, ExtractionRange range, ExtractionSourceKind source = ExtractionSourceKind.Generic)
        {
            token.ThrowIfCancellationRequested(); if (watch.Elapsed > TimeSpan.FromSeconds(3)) throw new ExtractionLimitException(); if (key.Length > 2048) throw new ExtractionLimitException(); var identity = (kind, key); if (items.TryGetValue(identity, out var old) && old.SourceKind >= source) return; if (items.Count >= 256 && !items.ContainsKey(identity)) throw new ExtractionLimitException(); items[identity] = new(kind, key, payload, confidence, range, source);
        }
        void Link(string raw, string? title, ExtractionRange range)
        {
            if (raw.Length > 2048) { notices.Add("long-url"); return; }
            if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https" or "mailto")) return; var url = uri.AbsoluteUri; var domain = uri.IdnHost.ToLowerInvariant(); var label = Clean(title);
            var noise = message.Bulk ? "bulk" : label is not null && Unsubscribe.IsMatch(label) ? "unsubscribe" : domain is "facebook.com" or "www.facebook.com" or "instagram.com" or "www.instagram.com" or "twitter.com" or "x.com" or "linkedin.com" or "www.linkedin.com" ? "social" : uri.AbsolutePath.Contains("redirect", StringComparison.OrdinalIgnoreCase) || uri.AbsolutePath.Contains("click", StringComparison.OrdinalIgnoreCase) && uri.Query.Length > 0 ? "tracking" : null;
            var mismatch = false; if (label is not null) { var visible = label.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + label : label; if (Uri.TryCreate(visible, UriKind.Absolute, out var shown) && shown.Scheme is "http" or "https") mismatch = !string.Equals(shown.IdnHost, uri.IdnHost, StringComparison.OrdinalIgnoreCase); }
            Add(LibraryKind.Link, Key(url), new(Title: label, Url: url, Domain: domain, NoiseReason: noise, LinkTextMismatch: mismatch), 0.95, range);
        }
        foreach (var source in message.StructuredData)
        {
            token.ThrowIfCancellationRequested();
            if (source.Format == "ical")
            {
                try { foreach (var document in calendar.ReadMany(source.Content)) { var draft = calendar.ReadDraft(document, "UTC"); Add(LibraryKind.Booking, "ical:" + Key(document.Uid), new(Title: draft.Summary, Identifier: document.Uid, Category: "event", Start: draft.Start, End: draft.End, TimeZoneId: document.TimeZoneId, Place: draft.Location, NeedsReview: document.TimeZoneId is null, AllDay: draft.AllDay), 0.95, new("structured", Locator: source.Locator), ExtractionSourceKind.Structured); } }
                catch (ArgumentException) { notices.Add("unsupported-calendar"); }
                continue;
            }
            if (source.Format != "jsonld") continue;
            try
            {
                using var json = JsonDocument.Parse(source.Content, new JsonDocumentOptions { MaxDepth = 32 }); var context = json.RootElement.ValueKind == JsonValueKind.Object ? Text(json.RootElement, "@context") : null; var validContext = context?.TrimEnd('/') is "https://schema.org" or "http://schema.org"; var count = 0;
                void Visit(JsonElement element, string path, int depth)
                {
                    if (++count > 1000 || depth > 24) throw new ExtractionLimitException();
                    if (element.ValueKind == JsonValueKind.Array) { var n = 0; foreach (var child in element.EnumerateArray()) Visit(child, path + "/" + n++, depth + 1); return; }
                    if (element.ValueKind != JsonValueKind.Object) return;
                    var type = Text(element, "@type") ?? ""; if (type.StartsWith("https://schema.org/", StringComparison.Ordinal) || type.StartsWith("http://schema.org/", StringComparison.Ordinal)) type = type[(type.LastIndexOf('/') + 1)..]; else if (!validContext) type = "";
                    var range = new ExtractionRange("structured", Locator: source.Locator + path);
                    if (type is "Order" or "Invoice")
                    {
                        var money = Object(element, "totalPaymentDue"); var amount = Number(element, "totalPrice") ?? Number(money, "value"); var currency = Text(element, "priceCurrency") ?? Text(money, "currency"); var merchant = Name(element, "seller") ?? Name(element, "provider") ?? message.SenderName ?? SenderDomain(message.Sender); var identifier = Text(element, "orderNumber") ?? Text(element, "confirmationNumber") ?? Text(element, "identifier") ?? Text(element, "invoiceNumber"); var date = Date(Text(element, "orderDate") ?? Text(element, "dateCreated"));
                        Add(LibraryKind.Receipt, "receipt:" + Key(type + "|" + (identifier ?? source.Locator + path)), new(Title: merchant, Provider: merchant, Identifier: identifier, Category: type.ToLowerInvariant(), Date: date, Amount: amount, Currency: Currency(currency), AttachmentId: ReceiptAttachment(message)?.Id, NeedsReview: date is null, AmountUncertain: amount is null || Currency(currency) is null, DateInferred: date is null), 0.95, range, ExtractionSourceKind.Structured);
                    }
                    if (type is "FlightReservation" or "LodgingReservation" or "HotelReservation" or "RentalCarReservation" or "FoodEstablishmentReservation" or "EventReservation")
                    {
                        var reservation = Object(element, "reservationFor"); var provider = Name(element, "provider") ?? Name(reservation, "airline") ?? Name(reservation, "provider") ?? Text(reservation, "name"); var identifier = Text(element, "reservationNumber") ?? Text(element, "reservationId"); var startText = Text(reservation, "departureTime") ?? Text(element, "checkinTime") ?? Text(element, "pickUpTime") ?? Text(element, "pickupTime") ?? Text(reservation, "startDate") ?? Text(element, "startTime"); var endText = Text(reservation, "arrivalTime") ?? Text(element, "checkoutTime") ?? Text(element, "dropOffTime") ?? Text(element, "dropoffTime") ?? Text(reservation, "endDate") ?? Text(element, "endTime"); var zone = Text(reservation, "timeZone") ?? Text(element, "timeZone"); var sourceZone = zone; var unsupportedZone = zone is not null && DateTimeZoneProviders.Tzdb.GetZoneOrNull(zone) is null; if (unsupportedZone) zone = null; var start = Time(startText, out var offset); var end = Time(endText, out var endOffset); var allDay = startText?.Length == 10 && endText?.Length == 10;
                        var timeUncertain = !ZoneMatches(start, zone, offset);
                        if (zone is not null && end is { } endLocal && endOffset is not null) { var parsedOffset = OffsetPattern.GeneralInvariant.Parse(endOffset); if (parsedOffset.Success) end = new OffsetDateTime(endLocal, parsedOffset.Value).ToInstant().InZone(DateTimeZoneProviders.Tzdb[zone]).LocalDateTime; else timeUncertain = true; }
                        if (zone is null && start is { } startLocal && end is { } endAt && offset is not null && endOffset is not null) { var a = OffsetPattern.GeneralInvariant.Parse(offset); var b = OffsetPattern.GeneralInvariant.Parse(endOffset); if (a.Success && b.Success) { start = new OffsetDateTime(startLocal, a.Value).ToInstant().InUtc().LocalDateTime; end = new OffsetDateTime(endAt, b.Value).ToInstant().InUtc().LocalDateTime; zone = "UTC"; timeUncertain = false; } }
                        if (allDay && zone is null) { zone = "UTC"; timeUncertain = false; }
                        timeUncertain |= unsupportedZone; if (!allDay && zone is not null && end is { } localEnd) { try { _ = DateTimeZoneProviders.Tzdb[zone].AtStrictly(localEnd); } catch (ArgumentException) { timeUncertain = true; } }
                        var place = Name(reservation, "departureAirport") ?? Name(reservation, "location") ?? Text(reservation, "address") ?? Text(element, "location"); var url = SafeUrl(Text(element, "url") ?? Text(reservation, "url"));
                        Add(LibraryKind.Booking, "booking:" + Key(type + "|" + (identifier ?? source.Locator + path)), new(Title: Text(reservation, "name") ?? provider, Provider: provider, Identifier: identifier, Category: type switch { "FlightReservation" => "flight", "LodgingReservation" or "HotelReservation" => "hotel", "RentalCarReservation" => "car", "FoodEstablishmentReservation" => "restaurant", _ => "event" }, Start: start, End: end, TimeZoneId: zone, SourceOffset: offset, Place: place, Url: url, NeedsReview: start is null || end is null || zone is null || end <= start || timeUncertain, AllDay: allDay, SourceStartText: Clean(startText, 128), SourceEndText: Clean(endText, 128), EndSourceOffset: endOffset, SourceTimeZoneId: sourceZone), 0.95, range, ExtractionSourceKind.Structured);
                    }
                    foreach (var property in element.EnumerateObject()) if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array) Visit(property.Value, path + "/" + property.Name, depth + 1);
                }
                Visit(json.RootElement, "", 0);
            }
            catch (Exception e) when (e is not ExtractionLimitException && e is JsonException or ArgumentException or OverflowException) { notices.Add("invalid-structured-data"); }
        }
        var linkText = message.Text;
        using (var html = new HtmlParser().ParseDocument(message.SanitizedHtml))
        {
            var i = 0; foreach (var anchor in html.QuerySelectorAll("a[href]")) { Link(anchor.GetAttribute("href")!, anchor.TextContent, new("html", Locator: "a:" + i++)); }
            if (message.TextDerivedFromHtml) { foreach (var anchor in html.QuerySelectorAll("a")) anchor.Remove(); linkText = html.Body?.TextContent ?? ""; }
        }
        foreach (Match match in Links.Matches(linkText)) { var value = match.Value.TrimEnd('.', ',', ';'); while (value.EndsWith(')') && value.Count(c => c == ')') > value.Count(c => c == '(')) value = value[..^1]; Link(value, value, new(message.TextDerivedFromHtml ? "html-text" : "text", match.Index, value.Length)); }
        foreach (var input in new[] { (Source: "subject", Text: message.Subject ?? ""), (Source: "text", Text: message.Text) }) foreach (Match match in Codes.Matches(input.Text))
            {
                var value = match.Groups["value"]; if (!value.Value.All(char.IsAsciiLetterOrDigit) || !value.Value.Any(char.IsAsciiDigit)) continue; var context = input.Text[Math.Max(0, match.Index - 32)..Math.Min(input.Text.Length, match.Index + match.Length + 16)]; if (ExcludeCode.IsMatch(context) && !Pattern("verification|security|one[- ]time|login|sign[- ]in|authentication|vérification|verificación|uthibitishaji|passcode|otp").IsMatch(match.Value)) continue; Add(LibraryKind.Code, "code:" + input.Source + ":" + value.Index.ToString(CultureInfo.InvariantCulture), new(Value: value.Value), 0.9, new(input.Source, value.Index, value.Length));
            }
        foreach (var compiled in RuleSet.Rules)
        {
            var rule = compiled.Data; foreach (Match match in compiled.Pattern.Matches(message.Text)) { var context = message.Text[Math.Max(0, match.Index - 80)..Math.Min(message.Text.Length, match.Index + match.Length + 80)]; if (!context.Contains(rule.Context, StringComparison.OrdinalIgnoreCase)) continue; var value = match.Value.ToUpperInvariant(); var known = SenderDomain(message.Sender) is { } domain && (domain == rule.Domain || domain.EndsWith("." + rule.Domain, StringComparison.OrdinalIgnoreCase)); Add(LibraryKind.Tracking, "tracking:" + rule.Id + ":" + Key(value), new(Value: value, Provider: rule.Name, Url: rule.UrlPrefix + Uri.EscapeDataString(value)), 0.9, new("text", match.Index, match.Length), known ? ExtractionSourceKind.Template : ExtractionSourceKind.Generic); }
        }
        if (!items.Values.Any(i => i.Kind == LibraryKind.Booking))
        {
            var booking = Pattern("(?:booking|reservation|confirmation)[ -]*(?:reference|number|#)[\\s:=-]+(?<id>[A-Z0-9-]{4,32})\\b").Match(message.Text);
            if (booking.Success && Pattern("booking|reservation|flight|hotel|rental|restaurant|event").IsMatch(message.Subject ?? ""))
            {
                string? Field(string label) { var match = Pattern("(?m)^(?:" + label + ")\\s*:\\s*(?<value>[^\\r\\n]{1,128})").Match(message.Text); return match.Success ? Clean(match.Groups["value"].Value) : null; }
                var from = Time(Field("Start|Departure|Check-in|Pickup"), out var offset); var until = Time(Field("End|Arrival|Check-out|Dropoff"), out var endOffset); var zone = Field("Time zone"); if (zone is not null && DateTimeZoneProviders.Tzdb.GetZoneOrNull(zone) is null) zone = null;
                Add(LibraryKind.Booking, "booking:template:" + Key(booking.Groups["id"].Value), new(Title: message.Subject, Provider: message.SenderName ?? SenderDomain(message.Sender), Identifier: booking.Groups["id"].Value, Category: "reservation", Start: from, End: until, TimeZoneId: zone, SourceOffset: offset, Place: Field("Location"), NeedsReview: from is null || until is null || until <= from || !ZoneMatches(from, zone, offset) || !ZoneMatches(until, zone, endOffset)), 0.7, new("text", booking.Index, booking.Length));
            }
        }
        if (!items.Values.Any(i => i.Kind == LibraryKind.Receipt) && (ReceiptWord.IsMatch(message.Subject ?? "") || ReceiptAttachment(message) is not null))
        {
            var match = Total.Match(message.Text); decimal? amount = null; string? currency = null; var uncertain = true;
            if (match.Success)
            {
                currency = Currency(match.Groups["currency"].Value) ?? Currency(match.Groups["suffix"].Value); if (Currency(match.Groups["currency"].Value) is { } first && Currency(match.Groups["suffix"].Value) is { } last && first != last) currency = null; CultureInfo? culture = null; try { if (message.DocumentCulture is { Length: <= 64 } id && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) culture = CultureInfo.GetCultureInfo(id); } catch (CultureNotFoundException) { }
                if (culture is not null && DocumentAmount(match.Groups["amount"].Value.Trim(), culture, out var parsed)) { amount = parsed; uncertain = currency is null; }
                else if (DocumentAmount(match.Groups["amount"].Value.Trim(), CultureInfo.InvariantCulture, out parsed)) amount = parsed;
            }
            var merchant = message.SenderName ?? SenderDomain(message.Sender); Add(LibraryKind.Receipt, "receipt:generic", new(Title: merchant, Provider: merchant, Category: "receipt", Date: null, Amount: amount, Currency: currency, AttachmentId: ReceiptAttachment(message)?.Id, NeedsReview: true, AmountUncertain: uncertain, DateInferred: true), 0.6, new("text", match.Success ? match.Index : null, match.Success ? match.Length : null));
        }
        if (watch.Elapsed > TimeSpan.FromSeconds(3)) throw new ExtractionLimitException();
        return new(items.Values.OrderBy(i => i.Kind).ThenBy(i => i.StableKey, StringComparer.Ordinal).ToArray(), notices.Order(StringComparer.Ordinal).ToArray());
    }
    private static LibraryAttachment? ReceiptAttachment(ParsedLibraryMessage message) => message.Attachments.FirstOrDefault(a => ReceiptWord.IsMatch(a.FileName) && (Path.GetExtension(a.FileName).ToLowerInvariant() is ".pdf" or ".png" or ".jpg" or ".jpeg"));
    private static string? SenderDomain(string? address) => address?.Contains('@') == true ? address[(address.LastIndexOf('@') + 1)..].ToLowerInvariant() : null;
    private static JsonElement Object(JsonElement element, string property) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Object ? value : default;
    private static string? Text(JsonElement element, string property) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? Clean(value.GetString(), 4096) : null;
    private static string? Name(JsonElement element, string property) => Text(element, property) ?? Text(Object(element, property), "name");
    private static decimal? Number(JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(property, out var value) || value.ValueKind is not (JsonValueKind.Number or JsonValueKind.String)) return null; var text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        if (text.Length > 64 || !Pattern("^[+-]?[0-9]{1,20}(?:\\.[0-9]{1,8})?$").IsMatch(text)) return null; return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ? amount : null;
    }
    private static bool DocumentAmount(string text, CultureInfo culture, out decimal amount)
    {
        amount = 0; var format = culture.NumberFormat; var group = format.NumberGroupSeparator; if (group.All(char.IsWhiteSpace)) text = text.Replace(" ", group, StringComparison.Ordinal).Replace("\u00A0", group, StringComparison.Ordinal).Replace("\u202F", group, StringComparison.Ordinal);
        var unsigned = text.TrimStart('+', '-'); var parts = unsigned.Split(format.NumberDecimalSeparator, StringSplitOptions.None); if (parts.Length > 2 || parts.Any(p => p.Length == 0) || parts.Length == 2 && parts[1].Any(c => !char.IsAsciiDigit(c))) return false;
        var groups = string.IsNullOrEmpty(group) ? [parts[0]] : parts[0].Split(group, StringSplitOptions.None); if (groups.Any(p => p.Length == 0 || p.Any(c => !char.IsAsciiDigit(c)))) return false;
        if (groups.Length > 1) { var sizes = format.NumberGroupSizes; for (var i = groups.Length - 1; i > 0; i--) { var size = sizes[Math.Min(groups.Length - 1 - i, sizes.Length - 1)]; if (size == 0 || groups[i].Length != size) return false; } var firstSize = sizes[Math.Min(groups.Length - 2, sizes.Length - 1)]; if (groups[0].Length > firstSize) return false; }
        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, culture, out amount);
    }
    private static string? Currency(string? value) => value is { Length: 3 } && value.All(char.IsAsciiLetter) && KnownCurrencies.Contains(value) ? value.ToUpperInvariant() : null;
    private static string? SafeUrl(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.AbsoluteUri : null;
    private static bool ZoneMatches(LocalDateTime? value, string? zone, string? sourceOffset)
    {
        if (value is null || zone is null) return false; if (sourceOffset is null) return true; var parsed = OffsetPattern.GeneralInvariant.Parse(sourceOffset); if (!parsed.Success) return false; try { return DateTimeZoneProviders.Tzdb[zone].AtStrictly(value.Value).Offset == parsed.Value; } catch (ArgumentException) { return false; }
    }
    private static LocalDate? Date(string? value)
    {
        if (value is null) return null; var date = LocalDatePattern.Iso.Parse(value); if (date.Success) return date.Value; var offset = OffsetDateTimePattern.ExtendedIso.Parse(value); if (offset.Success) return offset.Value.Date; var local = LocalDateTimePattern.ExtendedIso.Parse(value); return local.Success ? local.Value.Date : null;
    }
    private static LocalDateTime? Time(string? value, out string? offset)
    {
        offset = null; if (value is null) return null; var zoned = OffsetDateTimePattern.ExtendedIso.Parse(value); if (zoned.Success) { offset = zoned.Value.Offset.ToString(); return zoned.Value.LocalDateTime; }
        var local = LocalDateTimePattern.ExtendedIso.Parse(value); if (local.Success) return local.Value; var date = LocalDatePattern.Iso.Parse(value); return date.Success ? date.Value.AtMidnight() : null;
    }
}
