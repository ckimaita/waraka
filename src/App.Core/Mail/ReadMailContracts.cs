using NodaTime;

namespace App.Core.Mail;

public enum ReadMailStatus
{
    Idle,
    Loading,
    Ready,
    Partial,
    Offline,
    Error,
}

public sealed record ReadMailState(
    ReadMailStatus Status,
    string? Message = null,
    int LoadedCount = 0,
    int? TotalCount = null)
{
    public bool IsUsable => Status is ReadMailStatus.Ready or ReadMailStatus.Partial;
}

public sealed record MailFolder(
    string Id,
    string Name,
    string? Role,
    bool IsSelectable,
    int UnreadCount = 0);

public sealed record MailMessage(
    string Id,
    string FolderId,
    string? ThreadId,
    string? Subject,
    string? From,
    Instant? Date,
    long? Size,
    IReadOnlySet<string> Flags,
    bool HasAttachments,
    string? Snippet,
    string? FromName = null,
    Instant? Received = null, IReadOnlyList<string>? ProviderLabels = null)
{
    public bool IsUnread => !Flags.Any(flag => string.Equals(flag, "Seen", StringComparison.OrdinalIgnoreCase));
    public bool IsFlagged => Flags.Any(flag => string.Equals(flag, "Flagged", StringComparison.OrdinalIgnoreCase));
}

public sealed record MailMessageBody(
    string Id,
    string? PlainText,
    string? SanitizedHtml,
    IReadOnlyList<MailAttachment> Attachments, App.Core.Providers.MailReplyContext? ReplyContext = null, App.Core.Security.SmimeState Smime = App.Core.Security.SmimeState.None);

public sealed record MailAttachment(string Id, string? FileName, string? ContentType, long? Size);

public enum MailSort { Date, Sender, Subject, Size, DateOldest, SenderDescending, SubjectDescending, SizeSmallest }
public sealed record MailQuery(string? Text = null, string? Sender = null, Instant? From = null,
    Instant? Before = null, bool HasAttachment = false, MailSort Sort = MailSort.Date, bool UnreadFirst = false);

public sealed record MailWindowRequest(string FolderId, int Limit = 50, string? Cursor = null, MailQuery? Query = null)
{
    public int Limit { get; init; } = Limit is < 1 or > 500 ? throw new ArgumentOutOfRangeException(nameof(Limit)) : Limit;
}

public interface IReadMailService
{
    Task<MailMessage?> FindMessageAsync(string id, CancellationToken token = default) => Task.FromResult<MailMessage?>(null);
    Task<IReadOnlyList<MailFolder>> LoadFoldersAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MailMessage>> LoadWindowAsync(MailWindowRequest request, CancellationToken cancellationToken = default);
    Task<MailMessageBody> LoadBodyAsync(string messageId, bool allowRemoteContent = false, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MailMessage>> SearchAsync(string query, int limit = 100, CancellationToken cancellationToken = default);
}
