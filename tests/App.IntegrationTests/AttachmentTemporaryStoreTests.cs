using App.Platform.Attachments;

namespace App.IntegrationTests;

public sealed class AttachmentTemporaryStoreTests
{
    [Fact]
    public async Task RecoverySkipsActiveSessionThenRemovesOwnedAbandonedCopy()
    {
        var root = Path.Combine(Path.GetTempPath(), "waraka-recovery-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            string session;
            using (var active = new AttachmentTemporaryStore(root))
            {
                session = await active.GetSessionDirectoryAsync();
                var transfer = Path.Combine(session, ".waraka-handoff-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(transfer);
                await File.WriteAllTextAsync(Path.Combine(transfer, "fixture.txt"), "synthetic");
                using var other = new AttachmentTemporaryStore(root); await other.RecoverAsync();
                Assert.True(Directory.Exists(transfer));
            } // Simulate process lease release without normal cleanup.
            using var restarted = new AttachmentTemporaryStore(root); await restarted.RecoverAsync();
            Assert.False(Directory.Exists(session));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task UnprovenOwnershipAndUnexpectedTreesAreNeverSwept()
    {
        var root = Path.Combine(Path.GetTempPath(), "waraka-recovery-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var foreign = Path.Combine(root, "saved.txt"); await File.WriteAllTextAsync(foreign, "saved");
            string session;
            using (var active = new AttachmentTemporaryStore(root))
            {
                session = await active.GetSessionDirectoryAsync();
                var transfer = Path.Combine(session, ".waraka-handoff-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.Combine(transfer, "unexpected-tree"));
            }
            var unowned = Path.Combine(root, "attachment-handoffs", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(unowned);
            await File.WriteAllTextAsync(Path.Combine(unowned, ".owner"), "not a Waraka lease");
            using var restarted = new AttachmentTemporaryStore(root); await restarted.RecoverAsync();
            Assert.True(File.Exists(foreign)); Assert.True(Directory.Exists(session)); Assert.True(Directory.Exists(unowned));
        }
        finally { Directory.Delete(root, true); }
    }

    [WindowsFact]
    public async Task LockedCopySurvivesRecoveryAndCanBeRetriedLater()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Path.Combine(Path.GetTempPath(), "waraka-recovery-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            string session; string file;
            using (var active = new AttachmentTemporaryStore(root))
            {
                session = await active.GetSessionDirectoryAsync();
                var transfer = Path.Combine(session, ".waraka-handoff-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(transfer);
                file = Path.Combine(transfer, "fixture.txt"); await File.WriteAllTextAsync(file, "synthetic");
            }
            using var restarted = new AttachmentTemporaryStore(root);
            await using (var locked = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                await restarted.RecoverAsync(); Assert.True(File.Exists(file));
            }
            await restarted.RecoverAsync(); Assert.False(Directory.Exists(session));
        }
        finally { Directory.Delete(root, true); }
    }
}
