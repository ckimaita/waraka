using System.Security.Cryptography;
using System.Text;
using App.Core.Contacts;
using MimeKit;

namespace App.Mail.Contacts;

// Bounded UTF-8 vCard 3.0/4.0 text-field subset. External media are retained inertly, never fetched.
public sealed class VCardDocumentCodec : IContactDocumentCodec
{
    public IReadOnlyList<LocalContact> ReadMany(string document)
    {
        var lines = Unfold(document); var result = new List<LocalContact>(); List<string>? card = null; var cardLength = 0;
        foreach (var line in lines)
        {
            if (line.Equals("BEGIN:VCARD", StringComparison.OrdinalIgnoreCase)) { if (card is not null) throw Invalid(); card = []; cardLength = 0; }
            else if (line.Equals("END:VCARD", StringComparison.OrdinalIgnoreCase))
            {
                if (card is null || result.Count >= 1000) throw Invalid(); result.Add(ReadCard(card)); card = null;
            }
            else if (card is not null) { cardLength += line.Length; if (cardLength > 65536 || card.Count >= 1024 || Name(line) is "BEGIN" or "END") throw Invalid(); card.Add(line); }
            else if (!string.IsNullOrWhiteSpace(line)) throw Invalid();
        }
        if (card is not null || result.Count == 0) throw Invalid(); return result;
    }
    private static LocalContact ReadCard(IReadOnlyList<string> lines)
    {
        var version = lines.Where(l => Name(l) == "VERSION").Select(Value).ToArray(); if (version.Length != 1 || version[0] is not ("3.0" or "4.0")) throw Invalid();
        var names = lines.Where(l => Name(l) == "FN").Select(l => Decode(Value(l))).ToArray(); if (names.Length != 1 || string.IsNullOrWhiteSpace(names[0]) || names[0].Length > 512 || names[0].Any(char.IsControl)) throw Invalid();
        var emails = lines.Where(l => Name(l) == "EMAIL").Select(l => Decode(Value(l)).Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (emails.Length > 20 || emails.Any(e => e.Length > 320 || e.Any(char.IsControl) || !MailboxAddress.TryParse(e, out var parsed) || parsed.Address != e)) throw Invalid();
        var phones = lines.Where(l => Name(l) == "TEL").Select(l => Decode(Value(l))).Distinct(StringComparer.Ordinal).ToArray(); if (phones.Length > 20 || phones.Any(p => p.Length is 0 or > 100 || p.Any(char.IsControl))) throw Invalid();
        var notes = string.Join("\n", lines.Where(l => Name(l) == "NOTE").Select(l => Decode(Value(l)))); if (notes.Length > 32768) throw Invalid();
        var uids = lines.Where(l => Name(l) == "UID").Select(l => Decode(Value(l))).ToArray(); if (uids.Length > 1 || uids.Any(u => string.IsNullOrWhiteSpace(u) || u.Length > 1024 || u.Any(char.IsControl))) throw Invalid();
        var raw = "BEGIN:VCARD\r\n" + string.Join("\r\n", lines) + "\r\nEND:VCARD\r\n";
        var uid = uids.FirstOrDefault() ?? "urn:waraka:import:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
        return new(0, names[0], emails, phones, notes, uid, raw);
    }
    public string WriteMany(IReadOnlyList<LocalContact> contacts)
    {
        if (contacts.Count is < 1 or > 1000) throw Invalid(); var output = new StringBuilder();
        foreach (var contact in contacts)
        {
            if (contact.DisplayName.Length is 0 or > 512 || contact.DisplayName.Any(char.IsControl) || contact.Emails.Count > 20 || contact.Phones.Count > 20 || contact.Notes.Length > 32768) throw Invalid();
            var original = contact.RawVCard is { } raw ? Unfold(raw).Where(l => Name(l) is not ("BEGIN" or "END")).ToArray() : [];
            // Keep the source version and unknown fields. Supported fields are regenerated from current values.
            var version = original.FirstOrDefault(l => Name(l) == "VERSION") is { } v ? Value(v) : "4.0"; if (version is not ("3.0" or "4.0")) throw Invalid();
            var lines = new List<string> { "BEGIN:VCARD", "VERSION:" + version, "FN:" + Encode(contact.DisplayName) };
            var uid = contact.Uid ?? "urn:waraka:local:" + contact.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (uid.Any(char.IsControl) || uid.Length > 1024) throw Invalid(); lines.Add((version == "4.0" ? "UID;VALUE=text:" : "UID:") + Encode(uid));
            foreach (var email in contact.Emails) { if (email.Any(char.IsControl) || !MailboxAddress.TryParse(email, out var parsed) || parsed.Address != email) throw Invalid(); lines.Add(original.FirstOrDefault(l => Name(l) == "EMAIL" && string.Equals(Decode(Value(l)), email, StringComparison.OrdinalIgnoreCase)) ?? "EMAIL:" + Encode(email)); }
            foreach (var phone in contact.Phones) { if (phone.Any(char.IsControl) || phone.Length > 100) throw Invalid(); lines.Add(original.FirstOrDefault(l => Name(l) == "TEL" && Decode(Value(l)) == phone) ?? (version == "4.0" ? "TEL;VALUE=text:" : "TEL:") + Encode(phone)); }
            if (contact.Notes.Length > 0) lines.Add("NOTE:" + Encode(contact.Notes));
            foreach (var line in original.Where(l => Name(l) is not ("VERSION" or "FN" or "UID" or "EMAIL" or "TEL" or "NOTE"))) lines.Add(line);
            if (version == "3.0" && !lines.Any(l => Name(l) == "N")) lines.Add("N:;" + Encode(contact.DisplayName) + ";;;");
            lines.Add("END:VCARD"); foreach (var line in lines) AppendFolded(output, line);
            if (output.Length > 2_097_152) throw Invalid();
        }
        return output.ToString();
    }
    private static IReadOnlyList<string> Unfold(string document)
    {
        if (document.Length is 0 or > 2_097_152 || document.IndexOf('\0') >= 0) throw Invalid(); var result = new List<string>();
        using var reader = new StringReader(document.TrimStart('\uFEFF')); string? line; var count = 0;
        while ((line = reader.ReadLine()) is not null)
        {
            if (++count > 30000 || line.Length > 65536 || line.Any(c => char.IsControl(c) && c != '\t')) throw Invalid();
            if (line.StartsWith(' ') || line.StartsWith('\t')) { if (result.Count == 0 || result[^1].Length + line.Length > 65536) throw Invalid(); result[^1] += line[1..]; }
            else result.Add(line);
        }
        foreach (var text in result)
        {
            if (text.Length == 0) continue; var separator = Separator(text); if (separator < 1) throw Invalid();
            var header = text[..separator]; if (header.Contains("ENCODING=", StringComparison.OrdinalIgnoreCase) || header.Contains("CHARSET=", StringComparison.OrdinalIgnoreCase)) throw Invalid();
        }
        return result;
    }
    private static int Separator(string line)
    {
        var quoted = false; for (var i = 0; i < line.Length; i++) { if (line[i] == '"') quoted = !quoted; else if (line[i] == ':' && !quoted) return i; }
        return -1;
    }
    private static string Name(string line)
    {
        var end = Separator(line); if (end < 1) throw Invalid(); var name = line[..end].Split(';')[0]; var dot = name.LastIndexOf('.'); return name[(dot + 1)..].ToUpperInvariant();
    }
    private static string Value(string line) => line[(Separator(line) + 1)..];
    private static string Decode(string value)
    {
        var output = new StringBuilder(); for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\') { output.Append(value[i]); continue; }
            if (++i == value.Length) throw Invalid(); output.Append(value[i] is 'n' or 'N' ? '\n' : value[i] is '\\' or ',' or ';' ? value[i] : throw Invalid());
        }
        return output.ToString();
    }
    private static string Encode(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\r", "\n", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace(",", "\\,", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal);
    private static void AppendFolded(StringBuilder output, string line)
    {
        var octets = 0; foreach (var rune in line.EnumerateRunes())
        {
            var text = rune.ToString(); var size = Encoding.UTF8.GetByteCount(text); if (octets + size > 75) { output.Append("\r\n "); octets = 1; }
            output.Append(text); octets += size;
        }
        output.Append("\r\n");
    }
    private static ArgumentException Invalid() => new("ContactsVCardInvalid");
}
