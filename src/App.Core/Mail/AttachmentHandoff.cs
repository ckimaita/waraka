namespace App.Core.Mail;

public sealed record AttachmentHandoffPrompt(bool Opening, bool SaveOnly, bool OriginUnavailable, bool NativeConfirmationRequired = false);
public enum AttachmentHandoffResult { Saved, Opened, Cancelled, SaveOnly, ProtectionUnavailable, NativeRejected, Changed, Failed }

public interface IAttachmentHandoff
{
    Task CleanupAsync() => Task.CompletedTask;
    Task<AttachmentHandoffResult> ExecuteAsync(AttachmentOccurrence item, string? savePath,
        Func<Stream, CancellationToken, Task> download, Func<AttachmentHandoffPrompt, Task<bool>> confirm,
        Func<string, Task<bool>> launch, Func<bool> stillCurrent, CancellationToken cancellationToken = default);
}

public interface IAttachmentProtection
{
    Task<AttachmentCategory> InspectOfficeAsync(string path, string mime, CancellationToken cancellationToken = default) => Task.FromResult(AttachmentCategory.Unknown);
    Task<AttachmentProtection> CheckAsync(string path, CancellationToken cancellationToken = default);
}
