namespace App.Data.Models;

public sealed record MailMessageBodyRecord(long MessageId, string? TextBody, string? HtmlBody, string? SanitizedHtml, string? RawHeaders);
