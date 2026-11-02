using NodaTime;

namespace App.Core.Providers;

[Flags]
public enum ProviderCapability
{
    None = 0,
    Idle = 1,
    Qresync = 2,
    FreeBusy = 4,
    ServerSideSearch = 8,
    Labels = 16,
}

public enum ProviderErrorKind
{
    Authentication,
    Authorization,
    Network,
    RateLimited,
    Server,
    Local,
    Conflict,
    Unknown,
    DeliveryUncertain,
}

public sealed class ProviderException(ProviderErrorKind kind, string message, Exception? inner = null) : Exception(message, inner)
{
    public ProviderErrorKind Kind { get; } = kind;
}

public sealed record ProviderCapabilities(ProviderCapability Flags)
{
    public bool Supports(ProviderCapability capability) => (Flags & capability) == capability;
}

public sealed record AccountAuthentication(string AccessToken, Instant? ExpiresAt = null);
public sealed record AccountConnection(string AccountId, string DisplayName, string Address);
public sealed record FolderInfo(string Id, string Name, string? Role, bool IsSelectable);
public sealed record MessageHeader(string Id, string? ThreadId, string? Subject, string? From, Instant? Date, long? Size, IReadOnlySet<string> Flags, IReadOnlyList<AttachmentInfo>? Attachments = null, string? FromName = null, Instant? Received = null, IReadOnlyList<string>? ProviderLabels = null, App.Core.Contacts.ContactCaptureFacts? CaptureFacts = null, IReadOnlyList<string>? To = null, IReadOnlyList<string>? Cc = null);
public sealed record MailReplyContext(IReadOnlyList<string> ReplyTo, IReadOnlyList<string> To, IReadOnlyList<string> Cc, string? MessageId, IReadOnlyList<string>? References = null, bool WasEncrypted = false);
public sealed record MessageContent(string Id, string? Text, string? Html, IReadOnlyList<AttachmentInfo> Attachments, MailReplyContext? ReplyContext = null, App.Core.Security.SmimeState Smime = App.Core.Security.SmimeState.None, IReadOnlyList<App.Core.Library.StructuredMailData>? StructuredData = null, string? DocumentCulture = null, string? StructuredStatus = null);
public sealed record AttachmentInfo(string Id, string? FileName, string? ContentType, long? Size);
public sealed record MailFolderCheckpoint(long UidValidity, long? UidNext, long? HighestModSequence);
public sealed record MailFolderSnapshot(IReadOnlySet<string> MessageIds, MailFolderCheckpoint? Checkpoint = null);
public sealed record MailFolderChanges(MailFolderSnapshot Snapshot, IReadOnlyList<MessageHeader> Headers);
public sealed record CalendarInfo(string Id, string Name, string? TimeZoneId);
public sealed record CalendarChangeSet(IReadOnlyList<string> ChangedIds, IReadOnlyList<string> DeletedIds, string? NextToken);
public sealed record ContactBookInfo(string Id, string Name);
public sealed record ContactChangeSet(IReadOnlyList<string> ChangedIds, IReadOnlyList<string> DeletedIds, string? NextToken);

public interface IProvider
{
    ProviderCapabilities Capabilities { get; }
    Task TestConnectionAsync(CancellationToken cancellationToken = default);
}

public interface IAccountProvider : IProvider
{
    Task<AccountConnection> AuthenticateAsync(AccountAuthentication authentication, CancellationToken cancellationToken = default);
}

public interface IMailProvider : IProvider
{
    Task<bool> WaitForInboxChangeAsync(CancellationToken token = default) => Task.FromResult(false);
    Task DownloadAttachmentAsync(string messageId, string partId, Stream destination, CancellationToken token = default) => Task.FromException(new ProviderException(ProviderErrorKind.Local, "Attachment download unavailable."));
    Task<string> SaveDraftAsync(string? previousServerId, ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default) => Task.FromException<string>(new ProviderException(ProviderErrorKind.Local, "Server drafts are unavailable."));
    Task<MailFolderSnapshot?> GetFolderSnapshotAsync(string folderId, CancellationToken cancellationToken = default) => Task.FromResult<MailFolderSnapshot?>(null);
    Task<MailFolderChanges?> GetFolderChangesAsync(string folderId, MailFolderCheckpoint checkpoint, CancellationToken cancellationToken = default) => Task.FromResult<MailFolderChanges?>(null);
    Task<IReadOnlyList<FolderInfo>> ListFoldersAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MessageHeader>> FetchHeadersAsync(string folderId, int limit, string? cursor = null, CancellationToken cancellationToken = default);
    Task<MessageContent> FetchContentAsync(string messageId, CancellationToken cancellationToken = default);
    Task SetFlagsAsync(string messageId, IReadOnlySet<string> flags, CancellationToken cancellationToken = default);
    Task MoveAsync(string messageId, string destinationFolderId, CancellationToken cancellationToken = default);
    Task AppendAsync(string folderId, ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default);
    Task SendAsync(ReadOnlyMemory<byte> rawMessage, CancellationToken cancellationToken = default);
}

public interface ICalendarProvider : IProvider
{
    Task<IReadOnlyList<CalendarInfo>> ListCalendarsAsync(CancellationToken cancellationToken = default);
    Task<CalendarChangeSet> GetChangesAsync(string calendarId, string? syncToken = null, CancellationToken cancellationToken = default);
    Task PutEventAsync(string calendarId, string eventId, string iCalText, CancellationToken cancellationToken = default);
    Task DeleteEventAsync(string calendarId, string eventId, CancellationToken cancellationToken = default);
}

public interface IContactsProvider : IProvider
{
    Task<IReadOnlyList<ContactBookInfo>> ListBooksAsync(CancellationToken cancellationToken = default);
    Task<ContactChangeSet> GetChangesAsync(string bookId, string? syncToken = null, CancellationToken cancellationToken = default);
    Task PutContactAsync(string bookId, string contactId, string vCardText, CancellationToken cancellationToken = default);
    Task DeleteContactAsync(string bookId, string contactId, CancellationToken cancellationToken = default);
}
