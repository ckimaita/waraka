using App.Core.Mail;

namespace App.Platform.Attachments;

// Ownership is a private fixed root plus an exclusive live-session lease, never a persisted arbitrary path/PID.
public sealed class AttachmentTemporaryStore(string applicationDataDirectory) : IAttachmentTemporaryStore, IDisposable
{
    private readonly string root = Path.GetFullPath(Path.Combine(applicationDataDirectory, "attachment-handoffs"));
    private readonly SemaphoreSlim gate = new(1, 1);
    private FileStream? lease;
    private string? session;
    private bool closed;
    private const string OwnerFile = ".owner";

    public async Task<string> GetSessionDirectoryAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (closed) throw new InvalidOperationException();
            return await Task.Run(() =>
            {
                if (session is not null) return session;
                EnsureRoot();
                var id = Guid.NewGuid().ToString("N");
                var directory = Path.Combine(root, id);
                AttachmentHandoffService.CreatePrivateDirectory(directory);
                lease = new FileStream(Path.Combine(directory, OwnerFile), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
                var bytes = System.Text.Encoding.ASCII.GetBytes("waraka-temp-v1\n" + id);
                lease.Write(bytes); lease.Flush(true);
                session = directory;
                return directory;
            }, cancellationToken);
        }
        finally { gate.Release(); }
    }

    public async Task RecoverAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await Task.Run(() =>
            {
                EnsureRoot();
                foreach (var directory in Directory.EnumerateDirectories(root).Take(128))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!Guid.TryParseExact(Path.GetFileName(directory), "N", out _) || IsReparse(directory)) continue;
                    var owner = Path.Combine(directory, OwnerFile);
                    if (!File.Exists(owner) || IsReparse(owner)) continue;
                    try
                    {
                        using (var exclusive = new FileStream(owner, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                        {
                            if (exclusive.Length != 47) continue;
                            var bytes = new byte[47]; exclusive.ReadExactly(bytes);
                            if (System.Text.Encoding.ASCII.GetString(bytes) != "waraka-temp-v1\n" + Path.GetFileName(directory)) continue;
                            foreach (var transfer in Directory.EnumerateDirectories(directory).Take(256))
                            {
                                var name = Path.GetFileName(transfer);
                                if (!name.StartsWith(".waraka-handoff-", StringComparison.Ordinal) || !Guid.TryParseExact(name[16..], "N", out _) || IsReparse(transfer)) continue;
                                RemoveTransfer(transfer, directory);
                            }
                        }
                        RemoveEmptySession(directory);
                    }
                    catch (IOException) { /* Live/locked or partially removed session: skip; never force-close another process. */ }
                    catch (UnauthorizedAccessException) { /* Keep inaccessible data private. */ }
                }
            }, cancellationToken);
        }
        finally { gate.Release(); }
    }

    public async Task CloseSessionAsync()
    {
        await gate.WaitAsync();
        try
        {
            closed = true;
            await Task.Run(() =>
            {
                lease?.Dispose(); lease = null;
                if (session is not null) RemoveEmptySession(session);
            });
        }
        finally { gate.Release(); }
    }

    // Host disposal occurs after asynchronous shutdown; disposal alone leaves the provenance record for recovery.
    public void Dispose() { lease?.Dispose(); gate.Dispose(); }

    private void EnsureRoot()
    {
        if (Directory.Exists(root) && IsReparse(root)) throw new IOException();
        AttachmentHandoffService.CreatePrivateDirectory(root);
    }

    private static bool IsReparse(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static void RemoveTransfer(string transfer, string parent)
    {
        if (Path.GetDirectoryName(Path.GetFullPath(transfer)) != Path.GetFullPath(parent) || IsReparse(transfer)) return;
        // Attachments are never extracted into trees: reject unexpected subdirectories/reparse entries.
        var entries = Directory.EnumerateFileSystemEntries(transfer).Take(4097).ToArray();
        if (entries.Length > 4096 || entries.Any(path => IsReparse(path) || Directory.Exists(path))) return;
        foreach (var file in entries) File.Delete(file);
        Directory.Delete(transfer);
    }

    private void RemoveEmptySession(string directory)
    {
        try
        {
            if (Path.GetDirectoryName(Path.GetFullPath(directory)) != root || IsReparse(directory)) return;
            if (Directory.EnumerateFileSystemEntries(directory).Any(path => Path.GetFileName(path) != OwnerFile)) return;
            File.Delete(Path.Combine(directory, OwnerFile));
            Directory.Delete(directory);
        }
        catch (IOException) { /* Another cleanup or a live reader won the race. */ }
        catch (UnauthorizedAccessException) { }
    }
}
