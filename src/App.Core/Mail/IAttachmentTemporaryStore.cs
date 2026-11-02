namespace App.Core.Mail;

public interface IAttachmentTemporaryStore
{
    Task<string> GetSessionDirectoryAsync(CancellationToken cancellationToken = default);
    Task RecoverAsync(CancellationToken cancellationToken = default);
    Task CloseSessionAsync();
}
