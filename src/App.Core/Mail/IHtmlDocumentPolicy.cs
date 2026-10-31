namespace App.Core.Mail;

/// <summary>Required host boundary returning a sanitized body fragment without document metadata. Null selects readable plain text rather than loading an unguarded document.</summary>
public interface IHtmlDocumentPolicy
{
    GuardedHtmlDocument? Prepare(string html, bool allowRemoteContent);
    string? Sanitize(string html, bool allowRemoteContent);
}

public sealed record GuardedHtmlDocument(string Html, IReadOnlyDictionary<string, Uri> Links);
