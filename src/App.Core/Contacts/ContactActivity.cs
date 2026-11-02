using NodaTime;
namespace App.Core.Contacts;

public sealed record ContactMessage(string Id, string FolderId, string? Subject, Instant? Received);
public sealed record ContactActivity(IReadOnlyList<ContactMessage> Messages, IReadOnlyList<App.Core.Mail.AttachmentOccurrence> Files, long FileCount, bool HasAccount = true);
public interface IContactActivityService
{
    Task<ContactActivity> LoadAsync(long contactId, CancellationToken token = default);
}
