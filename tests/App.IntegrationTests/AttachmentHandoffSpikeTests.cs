using FileCategory = App.Core.Mail.AttachmentCategory;
using NativeState = App.Core.Mail.AttachmentProtection;
using HandoffPolicy = App.Core.Mail.AttachmentHandoffPolicy;
using HandoffDecision = App.Core.Mail.AttachmentDecision;
using System.Security.Cryptography;
using App.AttachmentHandoffSpike;

namespace App.IntegrationTests;

public sealed class AttachmentHandoffSpikeTests
{
    [Theory]
    [InlineData("report.exe", "application/pdf", "%PDF-1.4", FileCategory.Executable)]
    [InlineData("report.pdf", "application/pdf", "MZsynthetic", FileCategory.Mismatch)]
    [InlineData("report.pdf", "image/png", "%PDF-1.4", FileCategory.Mismatch)]
    [InlineData("report.pdf", "application/pdf", "unknown", FileCategory.Unknown)]
    [InlineData("report.pdf", "application/pdf", "%PDF-1.4", FileCategory.Ordinary)]
    [InlineData("report.PDF", "APPLICATION/PDF", "%PDF-1.4", FileCategory.Ordinary)]
    [InlineData("report.txt", "text/plain", "#! /bin/sh", FileCategory.Mismatch)]
    [InlineData("report.txt", "text/plain", "\ufeff  #!/bin/sh", FileCategory.Mismatch)]
    [InlineData("report.txt", "text/plain", "<script>synthetic</script>", FileCategory.Mismatch)]
    [InlineData("report.txt", "text/plain", "ordinary\ntext", FileCategory.Ordinary)]
    [InlineData("report.txt", "application/javascript", "ordinary", FileCategory.Unknown)]
    [InlineData("report.docx", "application/octet-stream", "PKsynthetic", FileCategory.Unknown)]
    [InlineData("report.docm", "application/octet-stream", "PKsynthetic", FileCategory.ActiveContent)]
    [InlineData("report.svg", "image/svg+xml", "<svg/>", FileCategory.ActiveContent)]
    [InlineData("report.zip", "application/zip", "PKsynthetic", FileCategory.Archive)]
    [InlineData("report.desktop", "text/plain", "synthetic", FileCategory.Executable)]
    [InlineData("report.command", "text/plain", "synthetic", FileCategory.Executable)]
    [InlineData("report.pkg", "application/octet-stream", "synthetic", FileCategory.Executable)]
    [InlineData("report.pdf.exe", "application/pdf", "%PDF-1.4", FileCategory.Executable)]
    [InlineData("../report.pdf", "application/pdf", "%PDF-1.4", FileCategory.Mismatch)]
    [InlineData("report.pdf ", "application/pdf", "%PDF-1.4", FileCategory.Mismatch)]
    public void ClassificationCombinesNamesMimeAndBytes(string name, string mime, string content, FileCategory expected) =>
        Assert.Equal(expected, HandoffPolicy.Classify(name, mime, System.Text.Encoding.UTF8.GetBytes(content)));

    [Fact]
    public void AllBlockedCategoriesAndNativeFailuresNeverReachFakeLauncher()
    {
        var launches = 0;
        foreach (var category in Enum.GetValues<FileCategory>())
        {
            foreach (var native in Enum.GetValues<NativeState>())
            {
                var decision = HandoffPolicy.Decide(true, category, native);
                Assert.Equal(category == FileCategory.Ordinary && native is NativeState.Protected or NativeState.PromptRequired ? HandoffDecision.ConfirmOpen : HandoffDecision.Block, decision);
                if (decision == HandoffDecision.Block) Assert.False(LaunchGate.TryOpen(category, native, true, () => launches++));
                Assert.False(LaunchGate.TryOpen(category, native, false, () => launches++));
            }
        }
        Assert.Equal(0, launches);
        Assert.True(LaunchGate.TryOpen(FileCategory.Ordinary, NativeState.Protected, true, () => launches++));
        Assert.Equal(1, launches);
    }

    [Fact]
    public void SaveWarnsOnMissingProtectionAndNeverOverridesNativeRejection()
    {
        foreach (var category in Enum.GetValues<FileCategory>())
        {
            Assert.Equal(HandoffDecision.Block, HandoffPolicy.Decide(false, category, NativeState.Rejected));
            Assert.Equal(HandoffDecision.ConfirmSave, HandoffPolicy.Decide(false, category, NativeState.Unavailable));
            Assert.Equal(HandoffDecision.ConfirmSave, HandoffPolicy.Decide(false, category, NativeState.PromptRequired));
            Assert.Equal(category == FileCategory.Ordinary ? HandoffDecision.AllowSave : HandoffDecision.ConfirmSave, HandoffPolicy.Decide(false, category, NativeState.Protected));
        }
    }

    [Fact]
    public void FileMutationInvalidatesPreviouslyCheckedContent()
    {
        var original = "synthetic attachment"u8.ToArray();
        var hash = SHA256.HashData(original);
        Assert.True(HandoffPolicy.SameContent(hash, original));
        Assert.False(HandoffPolicy.SameContent(hash, "changed attachment"u8));
        Assert.False(HandoffPolicy.SameContent(hash, []));
        var launches = 0;
        Assert.False(LaunchGate.TryOpen(FileCategory.Ordinary, NativeState.Protected, true, () => launches++, hash, () => "changed attachment"u8.ToArray()));
        Assert.False(LaunchGate.TryOpen(FileCategory.Ordinary, NativeState.Protected, true, () => launches++, hash, () => throw new FileNotFoundException()));
        Assert.Equal(0, launches);
        Assert.True(LaunchGate.TryOpen(FileCategory.Ordinary, NativeState.Protected, true, () => launches++, hash, () => original));
        Assert.Equal(1, launches);
    }

}
