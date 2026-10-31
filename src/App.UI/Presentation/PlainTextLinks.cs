using System.Text.RegularExpressions;

namespace App.UI.Presentation;

public static class PlainTextLinks
{
    public static IReadOnlyList<Uri> Find(string text)
    {
        try
        {
            return Regex.Matches(text[..Math.Min(text.Length, 262144)], "(?:https?://|mailto:)[^\\s<>\"']+", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1))
                .Take(64).Select(match => match.Value.TrimEnd('.', ',', ';', ')', ']'))
                .Select(value => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto" ? uri : null)
                .OfType<Uri>().DistinctBy(uri => uri.AbsoluteUri).ToArray();
        }
        catch (RegexMatchTimeoutException) { return []; }
    }
}
