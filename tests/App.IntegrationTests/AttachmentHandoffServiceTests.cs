using App.Core.Mail;
using App.Platform.Attachments;
using NodaTime;

namespace App.IntegrationTests;

public sealed class AttachmentHandoffServiceTests
{
    private static AttachmentOccurrence Item(string name = "sample.txt", string mime = "text/plain") => new(1, "message", "folder", name, mime, "other", 7, "received", null, null, Instant.FromUnixTimeSeconds(0), true);

    [Theory]
    [InlineData(AttachmentProtection.Rejected, AttachmentHandoffResult.NativeRejected)]
    [InlineData(AttachmentProtection.Unavailable, AttachmentHandoffResult.ProtectionUnavailable)]
    public async Task NativeFailuresNeverLaunch(AttachmentProtection native, AttachmentHandoffResult expected)
    {
        var protection = new Protection(native); var service = new AttachmentHandoffService(protection); var launches = 0; var prompts = 0;
        var result = await service.ExecuteAsync(Item(), null, Download, _ => { prompts++; return Task.FromResult(true); }, _ => { launches++; return Task.FromResult(true); }, () => true);
        Assert.Equal(expected, result); Assert.Equal(0, launches); Assert.Equal(0, prompts);
        Assert.False(Directory.Exists(protection.Directory));
    }

    [Theory]
    [InlineData("sample.exe")]
    [InlineData("sample.docm")]
    [InlineData("sample.zip")]
    [InlineData("sample.unknown")]
    public async Task SaveOnlyCategoriesNeverConsultLauncher(string name)
    {
        var service = new AttachmentHandoffService(new Protection(AttachmentProtection.Protected)); var launches = 0;
        var result = await service.ExecuteAsync(Item(name), null, Download, _ => throw new InvalidOperationException(), _ => { launches++; return Task.FromResult(true); }, () => true);
        Assert.Equal(AttachmentHandoffResult.SaveOnly, result); Assert.Equal(0, launches);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingProtectionSaveRequiresConsentAndPreservesOldFileUntilAccepted(bool accept)
    {
        var directory = Path.Combine(Path.GetTempPath(), "waraka-save-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "saved.txt"); await File.WriteAllTextAsync(path, "old file");
        try
        {
            var service = new AttachmentHandoffService(new Protection(AttachmentProtection.Unavailable)); var prompts = 0;
            var result = await service.ExecuteAsync(Item(), path, Download, async prompt =>
            {
                Assert.False(prompt.Opening); Assert.True(prompt.OriginUnavailable); prompts++;
                Assert.Equal("old file", await File.ReadAllTextAsync(path)); return accept;
            }, _ => throw new InvalidOperationException(), () => true);
            Assert.Equal(1, prompts); Assert.Equal(accept ? AttachmentHandoffResult.Saved : AttachmentHandoffResult.Cancelled, result);
            Assert.Equal(accept ? "content" : "old file", await File.ReadAllTextAsync(path));
            await service.CleanupAsync();
            Assert.True(File.Exists(path));
            Assert.Single(Directory.GetFileSystemEntries(directory));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task NativeRejectionNeverOverwritesExistingDestination()
    {
        var directory = Path.Combine(Path.GetTempPath(), "waraka-save-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "saved.txt"); await File.WriteAllTextAsync(path, "old file");
        try
        {
            var service = new AttachmentHandoffService(new Protection(AttachmentProtection.Rejected));
            var result = await service.ExecuteAsync(Item(), path, Download, _ => throw new InvalidOperationException(), _ => throw new InvalidOperationException(), () => true);
            Assert.Equal(AttachmentHandoffResult.NativeRejected, result); Assert.Equal("old file", await File.ReadAllTextAsync(path));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task MutationOrAccountChangeAfterConfirmationStopsPublication()
    {
        var directory = Path.Combine(Path.GetTempPath(), "waraka-save-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try
        {
            var protection = new Protection(AttachmentProtection.Unavailable); var service = new AttachmentHandoffService(protection);
            var path = Path.Combine(directory, "saved.txt");
            var result = await service.ExecuteAsync(Item(), path, Download, async _ => { await File.WriteAllTextAsync(protection.Path!, "changed"); return true; }, _ => throw new InvalidOperationException(), () => true);
            Assert.Equal(AttachmentHandoffResult.Changed, result); Assert.False(File.Exists(path));
            var current = true;
            result = await service.ExecuteAsync(Item(), path, Download, _ => { current = false; return Task.FromResult(true); }, _ => throw new InvalidOperationException(), () => current);
            Assert.Equal(AttachmentHandoffResult.Cancelled, result); Assert.False(File.Exists(path));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task RenameToExecutableRequiresSaveWarningEvenWhenOriginalIsOrdinary()
    {
        var directory = Path.Combine(Path.GetTempPath(), "waraka-save-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try
        {
            var service = new AttachmentHandoffService(new Protection(AttachmentProtection.Unavailable));
            var result = await service.ExecuteAsync(Item(), Path.Combine(directory, "saved.cmd"), Download, prompt => { Assert.True(prompt.SaveOnly); return Task.FromResult(false); }, _ => throw new InvalidOperationException(), () => true);
            Assert.Equal(AttachmentHandoffResult.Cancelled, result); Assert.Empty(Directory.GetFileSystemEntries(directory));
        }
        finally { Directory.Delete(directory, true); }
    }

    private static Task Download(Stream stream, CancellationToken token) => stream.WriteAsync("content"u8.ToArray(), token).AsTask();
    [Fact]
    public async Task ShutdownCancelsPendingConfirmationAndDrainsBeforeCleanup()
    {
        var root = Path.Combine(Path.GetTempPath(), "waraka-exit-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var service = new AttachmentHandoffService(new Protection(AttachmentProtection.Unavailable));
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var never = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var transfer = service.ExecuteAsync(Item(), Path.Combine(root, "saved.txt"), Download, _ => { started.SetResult(); return never.Task; }, _ => throw new InvalidOperationException(), () => true);
            await started.Task;
            await service.CleanupAsync().WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transfer);
            Assert.Empty(Directory.GetFileSystemEntries(root));
        }
        finally { Directory.Delete(root); }
    }
    [Fact]
    public async Task CancelledDownloadRemovesItsPrivateStagingDirectory()
    {
        string? directory = null;
        using var cancel = new CancellationTokenSource();
        var service = new AttachmentHandoffService(new Protection(AttachmentProtection.Unavailable));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ExecuteAsync(Item(), null, (stream, token) =>
        {
            directory = System.IO.Path.GetDirectoryName(((FileStream)stream).Name);
            cancel.Cancel(); token.ThrowIfCancellationRequested(); return Task.CompletedTask;
        }, _ => throw new InvalidOperationException(), _ => throw new InvalidOperationException(), () => true, cancel.Token));
        Assert.NotNull(directory); Assert.False(Directory.Exists(directory));
    }

    [WindowsFact]
    public async Task ConfirmedOpenHoldsCheckedBytesAndRetainsCopyForExternalApplication()
    {
        if (!OperatingSystem.IsWindows()) return;
        var protection = new ProtectedFile(); var service = new AttachmentHandoffService(protection);
        var launches = 0;
        try
        {
            var result = await service.ExecuteAsync(Item(), null, Download, prompt => { Assert.True(prompt.Opening); return Task.FromResult(true); }, async path =>
            {
                launches++; Assert.Equal("content", await File.ReadAllTextAsync(path));
                await Assert.ThrowsAsync<IOException>(() => File.WriteAllTextAsync(path, "replacement"));
                return true;
            }, () => true);
            Assert.Equal(AttachmentHandoffResult.Opened, result); Assert.Equal(1, launches); Assert.True(File.Exists(protection.Path));
            await using (var locked = File.Open(protection.Path!, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                await service.CleanupAsync();
                Assert.True(File.Exists(protection.Path));
            }
            await service.CleanupAsync();
            Assert.False(File.Exists(protection.Path));
        }
        finally
        {
            if (protection.Path is { } path && File.Exists(path))
            {
                var directory = System.IO.Path.GetDirectoryName(path)!;
                Assert.StartsWith(".waraka-handoff-", System.IO.Path.GetFileName(directory));
                File.Delete(path); Directory.Delete(directory);
            }
        }
    }

    private sealed class ProtectedFile : IAttachmentProtection
    {
        public string? Path { get; private set; }
        public async Task<AttachmentProtection> CheckAsync(string path, CancellationToken cancellationToken = default)
        {
            Path = path;
            await File.WriteAllTextAsync(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=4\r\n", cancellationToken);
            return AttachmentProtection.Protected;
        }
    }
    private sealed class Protection(AttachmentProtection state) : IAttachmentProtection
    {
        public string? Path { get; private set; }
        public string? Directory => System.IO.Path.GetDirectoryName(Path);
        public Task<AttachmentProtection> CheckAsync(string path, CancellationToken cancellationToken = default) { Path = path; return Task.FromResult(state); }
    }
}
