using NodaTime;

namespace App.Core.Mail;

public sealed record AttachmentQuery(string Search = "", string? Direction = null, IReadOnlyList<string>? Types = null,
    string? Sender = null, Instant? Since = null, Instant? Before = null, long? MinimumBytes = null, long? MaximumBytes = null,
    string Sort = "newest", int Offset = 0, int Limit = 100, bool BySender = false, string? MessageId = null, long? ContactId = null);
public sealed record AttachmentOccurrence(long Id, string MessageId, string FolderId, string FileName, string? MimeType, string TypeGroup,
    long? Size, string Direction, string? Sender, string? Subject, Instant Received, bool IsCached, byte[]? Thumbnail = null,
    long? SenderMatchCount = null, string? SenderGroupKey = null, string? SenderDisplayName = null);
public sealed record AttachmentPage(IReadOnlyList<AttachmentOccurrence> Items, long Total);
public interface IAttachmentService
{
    Task<AttachmentPage> QueryAsync(AttachmentQuery query, CancellationToken token = default);
    Task CopyToAsync(long id, Stream destination, CancellationToken token = default);
    Task<byte[]?> PreviewAsync(long id, bool download = false, CancellationToken token = default) => Task.FromResult<byte[]?>(null);
}
public interface IImageThumbnailer
{
    Task<byte[]?> CreateAsync(byte[] data, string mimeType, CancellationToken token = default);
}

public static class AttachmentNames
{
    public static string Safe(string name)
    {
        var leaf = name.Replace('\\', '/').Split('/').LastOrDefault() ?? "";
        var safe = new string(leaf.Where(c => !char.IsControl(c) && !"<>:\"/\\|?*".Contains(c) && c is not ('\u202a' or '\u202b' or '\u202c' or '\u202d' or '\u202e' or '\u2066' or '\u2067' or '\u2068' or '\u2069')).ToArray()).Trim().TrimEnd('.');
        if (safe.Length > 180) safe = safe[..180];
        var stem = safe.Split('.')[0];
        if (stem.Equals("CON", StringComparison.OrdinalIgnoreCase) || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase) || stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
            (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) && char.IsAsciiDigit(stem[3]))) safe = "_" + safe;
        return string.IsNullOrWhiteSpace(safe) || safe is "." or ".." ? "attachment" : safe;
    }
    public static string TypeGroup(string? mime, string name) => mime?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true ? "images" : Path.GetExtension(name).ToLowerInvariant() switch
    { ".pdf" => "pdf", ".doc" or ".docx" or ".odt" => "word", ".xls" or ".xlsx" or ".ods" => "excel", ".zip" or ".gz" or ".tar" or ".7z" or ".rar" => "archives", _ => "other" };
}
