namespace App.Mail.Rendering;

public static class InlineImagePolicy
{
    public const int MaximumBytes = 5 * 1024 * 1024;
    public static bool IsSafe(string mime, ReadOnlySpan<byte> bytes) => bytes.Length <= MaximumBytes && (mime switch
    {
        "image/png" => bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
        "image/jpeg" => bytes.StartsWith(new byte[] { 255, 216, 255 }),
        "image/gif" => bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8),
        "image/webp" => bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8),
        _ => false
    });
    public static bool IsSafeDataUri(string? source)
    {
        if (source is null || source.Length > MaximumBytes * 4 / 3 + 100 || !source.StartsWith("data:", StringComparison.Ordinal)) return false;
        var separator = source.IndexOf(";base64,", StringComparison.Ordinal);
        if (separator < 5) return false;
        try { return IsSafe(source[5..separator], Convert.FromBase64String(source[(separator + 8)..])); }
        catch (FormatException) { return false; }
    }
}
