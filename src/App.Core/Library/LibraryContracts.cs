using NodaTime;
using App.Core.Calendar;
namespace App.Core.Library;

public enum LibraryTab { Files, Links, CodesAndBookings, Receipts }
public sealed record LibrarySource(long AccountId, long MessageId, long FolderId, string? Sender, string? SenderName, string? Subject, Instant? Received, Instant? Sent);
public sealed record LibraryItem(long Id, LibraryKind Kind, LibraryPayload Payload, double Confidence, ExtractionRange SourceRange, ExtractionSourceKind SourceKind, LibrarySource Source, long SourceCount, bool Reviewed, bool SourceChanged, string GroupKey)
{ public override string ToString() => nameof(LibraryItem); }
public sealed record LibraryQuery(LibraryTab Tab = LibraryTab.Links, string Search = "", string Domain = "", string Sender = "", LocalDate? Since = null, LocalDate? Before = null, int? Year = null, decimal? MinimumAmount = null, decimal? MaximumAmount = null, string Currency = "", bool ShowAll = false, int Offset = 0, int Limit = 100, long? MessageId = null, LibraryKind? Kind = null, string Merchant = "");
public sealed record LibraryPage(IReadOnlyList<LibraryItem> Items, long Total, IReadOnlyDictionary<string, decimal> Totals, long EligibleMessages = 0, long ProcessedMessages = 0, long LimitedMessages = 0);
public sealed record LibraryPreferences(bool StripTracking = false, bool ClearCodeClipboard = false, int HideCodesAfterMinutes = 0);
public sealed record LibraryWorkItem(long AccountId, long MessageId, string Extractor, int Version, string BodyHash, long Revision)
{ public string Key => $"extract:{AccountId}:{MessageId}:{Extractor}:{Version}:{Revision}"; }
public interface ILibraryExtractionWorker
{
    Task<IReadOnlyList<LibraryWorkItem>> FindPendingAsync(long accountId, CancellationToken token = default);
    Task ProcessAsync(LibraryWorkItem work, CancellationToken token = default);
}
public interface ILibraryService
{
    long? AccountId { get; }
    Task<LibraryPage> QueryAsync(LibraryQuery query, CancellationToken token = default);
    Task<LibraryItem?> FindAsync(long id, CancellationToken token = default);
    Task<IReadOnlyList<LibrarySource>> FindSourcesAsync(long itemId, CancellationToken token = default);
    Task DismissAsync(long id, CancellationToken token = default);
    Task ReviewAsync(long id, LibraryPayload payload, CancellationToken token = default);
    Task<LibraryPreferences> PreferencesAsync(CancellationToken token = default);
    Task SavePreferencesAsync(LibraryPreferences preferences, CancellationToken token = default);
    Task<byte[]> ExportReceiptsAsync(LibraryQuery query, IReadOnlyList<string> headers, CancellationToken token = default);
    Task<long> AddBookingAsync(long id, long calendarId, CalendarEventDraft draft, CancellationToken token = default);
}
