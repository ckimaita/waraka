namespace App.Data.Models;

public sealed record MessageListItem(
    long Id,
    long FolderId,
    string? Subject,
    string? FromAddress,
    string? FromName,
    long? DateUtc,
    long? Size,
    int Flags,
    bool HasAttachments,
    string BodyState,
    string? Snippet, long? ReceivedUtc = null, IReadOnlyList<string>? ProviderLabels = null);
