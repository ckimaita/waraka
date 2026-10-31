namespace App.Data.Models;

public sealed record MailMessageBodyRecord(long MessageId, string? TextBody, string? HtmlBody, string? SanitizedHtml, string? RawHeaders, App.Core.Security.SmimeState Smime = App.Core.Security.SmimeState.None);
