using System.Globalization;

namespace App.Mail.Accounts;

/// <summary>Offline PSL matching including wildcard and exception rules; no runtime list downloads.</summary>
public sealed class PublicSuffixDomains
{
    private readonly Lazy<HashSet<string>> rules;
    public PublicSuffixDomains() => rules = new(() => Parse(ReadEmbedded()));
    public PublicSuffixDomains(string list) => rules = new(() => Parse(list));
    private static HashSet<string> Parse(string list) => list.Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0 && !s.StartsWith("//"))
        .Select(s => s.StartsWith('!') ? "!" + Normalize(s[1..]) : s.StartsWith("*.") ? "*." + Normalize(s[2..]) : Normalize(s)).ToHashSet(StringComparer.Ordinal);

    public static string Normalize(string host) => new IdnMapping().GetAscii(host.TrimEnd('.')).ToLowerInvariant();

    public string? RegistrableDomain(string host)
    {
        var labels = Normalize(host).Split('.');
        var suffixLength = 1;
        for (var i = 0; i < labels.Length; i++)
        {
            var candidate = string.Join('.', labels[i..]);
            if (rules.Value.Contains("!" + candidate)) return i > 0 ? candidate : host;
            if (rules.Value.Contains(candidate)) suffixLength = Math.Max(suffixLength, labels.Length - i);
            if (i > 0 && rules.Value.Contains("*." + candidate)) suffixLength = Math.Max(suffixLength, labels.Length - i + 1);
        }
        return labels.Length <= suffixLength ? null : string.Join('.', labels[^(suffixLength + 1)..]);
    }

    private static string ReadEmbedded()
    {
        using var stream = typeof(PublicSuffixDomains).Assembly.GetManifestResourceStream("App.Mail.Accounts.Resources.public_suffix_list.dat")!;
        using var reader = new StreamReader(stream); return reader.ReadToEnd();
    }
}
