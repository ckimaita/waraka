using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using App.Core.Mail;

namespace App.Platform.Attachments;

public sealed class AttachmentHandoffService(IAttachmentProtection protection, IAttachmentTemporaryStore? temporaryStore = null) : IAttachmentHandoff, IDisposable
{
    private readonly SemaphoreSlim transfers = new(1, 1);
    private readonly CancellationTokenSource shutdown = new();
    private readonly Dictionary<string, string> staging = new(StringComparer.Ordinal);

    public void Dispose()
    {
        shutdown.Dispose();
        transfers.Dispose();
    }

    public async Task<AttachmentHandoffResult> ExecuteAsync(AttachmentOccurrence item, string? savePath,
        Func<Stream, CancellationToken, Task> download, Func<AttachmentHandoffPrompt, Task<bool>> confirm,
        Func<string, Task<bool>> launch, Func<bool> stillCurrent, CancellationToken cancellationToken = default)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, shutdown.Token);
        await transfers.WaitAsync(linked.Token);
        try { return await ExecuteCoreAsync(item, savePath, download, confirm, launch, stillCurrent, linked.Token); }
        finally { transfers.Release(); }
    }

    public async Task CleanupAsync()
    {
        await shutdown.CancelAsync();
        await transfers.WaitAsync(CancellationToken.None);
        try
        {
            await Task.Run(() =>
            {
                foreach (var entry in staging.ToArray())
                {
                    RemoveStaging(entry.Key, entry.Value);
                    if (!Directory.Exists(entry.Key)) staging.Remove(entry.Key);
                }
            }, CancellationToken.None);
            if (temporaryStore is not null) await temporaryStore.CloseSessionAsync();
        }
        finally { transfers.Release(); }
    }

    private async Task<AttachmentHandoffResult> ExecuteCoreAsync(AttachmentOccurrence item, string? savePath,
        Func<Stream, CancellationToken, Task> download, Func<AttachmentHandoffPrompt, Task<bool>> confirm,
        Func<string, Task<bool>> launch, Func<bool> stillCurrent, CancellationToken cancellationToken = default)
    {
        var opening = savePath is null;
        var parent = opening ? (temporaryStore is null ? Path.GetTempPath() : await temporaryStore.GetSessionDirectoryAsync(cancellationToken)) : Path.GetDirectoryName(Path.GetFullPath(savePath!))!;
        var directory = Path.GetFullPath(Path.Combine(parent, ".waraka-handoff-" + Guid.NewGuid().ToString("N")));
        var name = opening ? AttachmentNames.Safe(item.FileName) : Path.GetFileName(savePath!);
        if (!string.Equals(name, AttachmentNames.Safe(name), StringComparison.Ordinal)) return AttachmentHandoffResult.Failed;
        var path = Path.Combine(directory, AttachmentNames.Safe(item.FileName));
        var retained = false;
        try
        {
            if (!stillCurrent()) return AttachmentHandoffResult.Cancelled;
            await Task.Run(() => CreatePrivateDirectory(directory), cancellationToken);
            staging[directory] = parent;
            await Task.Run(async () =>
            {
                await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
                await download(target, cancellationToken);
            }, cancellationToken);
            var initial = await InspectAsync(path, item.FileName, item.MimeType, cancellationToken);
            if (initial.Category == AttachmentCategory.Unknown && item.FileName == AttachmentNames.Safe(item.FileName) && Path.GetExtension(item.FileName).ToLowerInvariant() is ".docx" or ".xlsx" or ".pptx")
                initial.Category = await protection.InspectOfficeAsync(path, item.MimeType ?? "", cancellationToken);
            var targetCategory = await InspectAsync(path, name, item.MimeType, cancellationToken);
            var category = initial.Category == AttachmentCategory.Ordinary ? (string.Equals(Path.GetExtension(name), Path.GetExtension(item.FileName), StringComparison.OrdinalIgnoreCase) ? initial.Category : targetCategory.Category) : initial.Category;
            if (opening && category != AttachmentCategory.Ordinary) return AttachmentHandoffResult.SaveOnly;
            var native = await Task.Run(() => protection.CheckAsync(path, cancellationToken), cancellationToken);
            if (native == AttachmentProtection.Rejected) return AttachmentHandoffResult.NativeRejected;
            if (!await MatchesAsync(path, initial.Hash, cancellationToken)) return AttachmentHandoffResult.Changed;
            if (!opening && !string.Equals(Path.GetFileName(path), name, StringComparison.Ordinal))
            {
                var renamed = Path.Combine(directory, name);
                await Task.Run(() => File.Move(path, renamed), cancellationToken); path = renamed;
                var finalPolicy = await Task.Run(() => protection.CheckAsync(path, cancellationToken), cancellationToken);
                if (finalPolicy == AttachmentProtection.Rejected) return AttachmentHandoffResult.NativeRejected;
                if (!IsProtected(finalPolicy)) native = AttachmentProtection.Unavailable;
                else if (IsProtected(native) && finalPolicy == AttachmentProtection.PromptRequired) native = AttachmentProtection.PromptRequired;
                if (!await MatchesAsync(path, initial.Hash, cancellationToken)) return AttachmentHandoffResult.Changed;
            }
            if (opening && !IsProtected(native)) return AttachmentHandoffResult.ProtectionUnavailable;
            var needsWarning = opening || category != AttachmentCategory.Ordinary || native != AttachmentProtection.Protected;
            if (needsWarning && !await confirm(new(opening, category != AttachmentCategory.Ordinary, !IsProtected(native), native == AttachmentProtection.PromptRequired)).WaitAsync(cancellationToken)) return AttachmentHandoffResult.Cancelled;
            cancellationToken.ThrowIfCancellationRequested();
            if (!stillCurrent()) return AttachmentHandoffResult.Cancelled;
            if (!await MatchesAsync(path, initial.Hash, cancellationToken)) return AttachmentHandoffResult.Changed;
            if (IsProtected(native) && !await Task.Run(() => HasOrigin(path), cancellationToken)) return AttachmentHandoffResult.ProtectionUnavailable;
            if (opening)
            {
                // Keep a read lease across handoff so the checked bytes cannot be changed by another writer.
                await using var lease = await Task.Run(() => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true), cancellationToken);
                var leaseHash = await Task.Run(() => SHA256.HashDataAsync(lease, cancellationToken).AsTask(), cancellationToken);
                if (!CryptographicOperations.FixedTimeEquals(initial.Hash, leaseHash)) return AttachmentHandoffResult.Changed;
                if (!await Task.Run(() => HasOrigin(path), cancellationToken)) return AttachmentHandoffResult.ProtectionUnavailable;
                if (!stillCurrent()) return AttachmentHandoffResult.Cancelled;
                if (!await launch(path).WaitAsync(cancellationToken)) return AttachmentHandoffResult.Failed;
                // Owner policy: retain during this session, then attempt removal when Waraka closes.
                retained = true;
                return AttachmentHandoffResult.Opened;
            }
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!stillCurrent()) throw new OperationCanceledException(cancellationToken);
                // Staging is in the destination's parent: rename, not cross-volume copy. Existing destination is never truncated before validation.
                File.Move(path, Path.GetFullPath(savePath!), true);
            }, cancellationToken);
            return AttachmentHandoffResult.Saved;
        }
        finally
        {
            if (!retained) await Task.Run(() =>
            {
                RemoveStaging(directory, parent);
                if (!Directory.Exists(directory)) staging.Remove(directory);
            }, CancellationToken.None);
        }
    }

    private static async Task<(AttachmentCategory Category, byte[] Hash)> InspectAsync(string path, string name, string? mime, CancellationToken token) => await Task.Run(async () =>
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        if (file.Length > 104857600) throw new InvalidDataException();
        var hash = await SHA256.HashDataAsync(file, token); file.Position = 0;
        var bytes = new byte[(int)Math.Min(file.Length, 65536)]; await file.ReadExactlyAsync(bytes, token);
        var category = AttachmentHandoffPolicy.Classify(name, mime, bytes);
        if (file.Length > bytes.Length && Path.GetExtension(name).Equals(".txt", StringComparison.OrdinalIgnoreCase)) category = AttachmentCategory.Unknown;
        return (category, hash);
    }, token);

    private static Task<bool> MatchesAsync(string path, byte[] hash, CancellationToken token) => Task.Run(async () =>
    {
        try
        {
            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
            if (file.Length > 104857600) return false;
            var current = await SHA256.HashDataAsync(file, token);
            return CryptographicOperations.FixedTimeEquals(hash, current);
        }
        catch (FileNotFoundException) { return false; }
    }, token);

    private static bool IsProtected(AttachmentProtection state) => state is AttachmentProtection.Protected or AttachmentProtection.PromptRequired;

    internal static void CreatePrivateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            using var identity = WindowsIdentity.GetCurrent();
            var security = new DirectorySecurity(); security.SetAccessRuleProtection(true, false);
            security.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(path).Create(security);
        }
        else Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static bool HasOrigin(string path)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try { return File.ReadAllLines(path + ":Zone.Identifier").Any(line => line.Trim() is "ZoneId=3" or "ZoneId=4"); }
        catch (IOException) { return false; }
    }

    private static void RemoveStaging(string directory, string parent)
    {
        var resolved = Path.GetFullPath(directory);
        if (!string.Equals(Path.GetDirectoryName(resolved), Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)), StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(resolved).StartsWith(".waraka-handoff-", StringComparison.Ordinal)) throw new InvalidOperationException();
        try
        {
            if (Directory.Exists(resolved) && (File.GetAttributes(resolved) & FileAttributes.ReparsePoint) == 0) Directory.Delete(resolved, true);
        }
        catch (IOException) { /* A native/security service may still hold a handle. Leave the private directory intact. */ }
        catch (UnauthorizedAccessException) { /* Do not weaken permissions to force cleanup. */ }
    }
}
