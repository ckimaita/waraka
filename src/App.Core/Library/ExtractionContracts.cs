using NodaTime;
namespace App.Core.Library;

public enum LibraryKind { Link, Code, Tracking, Booking, Receipt }
public enum ExtractionSourceKind { Generic, Template, Structured }
public sealed record ExtractionRange(string Source, int? Start = null, int? Length = null, string? Locator = null);
public sealed record StructuredMailData(string Format, string Content, string Locator);
public sealed record LibraryAttachment(long Id, string FileName, string? ContentType);
public sealed record ParsedLibraryMessage(long MessageId, long AccountId, string? Sender, string? SenderName, string? Subject, Instant? Received, string Text, string SanitizedHtml, IReadOnlyList<StructuredMailData> StructuredData, IReadOnlyList<LibraryAttachment> Attachments, bool Bulk = false, string? DocumentCulture = null, bool TextDerivedFromHtml = false);
public sealed record LibraryPayload(string? Title = null, string? Value = null, string? Url = null, string? Domain = null, string? Provider = null, string? Identifier = null, string? Category = null, LocalDateTime? Start = null, LocalDateTime? End = null, string? TimeZoneId = null, string? SourceOffset = null, string? Place = null, LocalDate? Date = null, decimal? Amount = null, string? Currency = null, long? AttachmentId = null, bool NeedsReview = false, bool AmountUncertain = false, bool DateInferred = false, string? NoiseReason = null, bool LinkTextMismatch = false, bool AllDay = false, string? SourceStartText = null, string? SourceEndText = null, string? EndSourceOffset = null, string? SourceTimeZoneId = null);
public sealed record ExtractedLibraryItem(LibraryKind Kind, string StableKey, LibraryPayload Payload, double Confidence, ExtractionRange SourceRange, ExtractionSourceKind SourceKind);
public sealed record ExtractionBatch(IReadOnlyList<ExtractedLibraryItem> Items, IReadOnlyList<string> Notices);
public interface IExtractor
{
    string Id { get; }
    int Version { get; }
    ExtractionBatch Extract(ParsedLibraryMessage message, CancellationToken token = default);
}
public sealed class ExtractionLimitException() : ArgumentException("LibraryExtractionLimit");
