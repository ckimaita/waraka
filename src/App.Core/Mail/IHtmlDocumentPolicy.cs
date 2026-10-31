namespace App.Core.Mail;

/// <summary>Required host boundary. Null selects readable plain text rather than loading an unguarded document.</summary>
public interface IHtmlDocumentPolicy
{
    string? Sanitize(string html, bool allowRemoteContent);
}
