namespace App.Core.Mail;

public enum MailAction { MarkRead, MarkUnread, Flag, Unflag, Archive, Delete, Junk, Move }
public interface IMailActionService
{
    Task ApplyAsync(IReadOnlyList<string> messageIds, MailAction action, string? destinationFolderId = null, CancellationToken token = default);
}
