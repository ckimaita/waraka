using System.Text.Json;
using App.Core.Mail;
using App.Platform.Attachments;
using NodaTime;

namespace App.AttachmentHandoffSpike;

internal static class ProductionHandoffProbe
{
    public static async Task<int> RunAsync(string executable, string report)
    {
        if (!OperatingSystem.IsWindows()) return 2;
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "waraka-s8-production-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(root);
        string? opened = null;
        try
        {
            var service = new AttachmentHandoffService(new AttachmentProtectionWorker(executable));
            var item = new AttachmentOccurrence(1, "synthetic", "synthetic", "sample.txt", "text/plain", "other", 7, "received", null, null, Instant.FromUnixTimeSeconds(0), true);
            Task Download(Stream stream, CancellationToken token) => stream.WriteAsync("content"u8.ToArray(), token).AsTask();
            var prompts = 0; var fakeLaunches = 0;
            var saved = Path.Combine(root, "saved.txt");
            var saveResult = await service.ExecuteAsync(item, saved, Download, _ => { prompts++; return Task.FromResult(true); }, _ => throw new InvalidOperationException(), () => true);
            var originPreserved = File.Exists(saved + ":Zone.Identifier");
            var saveBytesMatch = File.Exists(saved) && await File.ReadAllTextAsync(saved) == "content";
            var openResult = await service.ExecuteAsync(item, null, Download, _ => { prompts++; return Task.FromResult(true); }, async path =>
            {
                opened = path; fakeLaunches++;
                return await File.ReadAllTextAsync(path) == "content";
            }, () => true);
            var rejected = await service.ExecuteAsync(item with { FileName = "sample.cmd", MimeType = "application/octet-stream" }, saved, Download,
                _ => throw new InvalidOperationException(), _ => throw new InvalidOperationException(), () => true);
            var existingPreserved = await File.ReadAllTextAsync(saved) == "content";
            var passed = saveResult == AttachmentHandoffResult.Saved && originPreserved && saveBytesMatch && openResult == AttachmentHandoffResult.Opened && fakeLaunches == 1 && prompts == 2 && rejected == AttachmentHandoffResult.NativeRejected && existingPreserved;
            await File.WriteAllTextAsync(report, JsonSerializer.Serialize(new { passed, syntheticOnly = true, actualAttachmentLaunches = 0, save = saveResult.ToString(), originPreserved, saveBytesMatch, open = openResult.ToString(), fakeLaunches, prompts, rejected = rejected.ToString(), existingPreserved }));
            return passed ? 0 : 1;
        }
        finally
        {
            Cleanup(opened, root);
        }
    }

    private static void Cleanup(string? opened, string root)
    {
        // Both locations are freshly generated synthetic fixtures, never arbitrary caller-supplied directories.
        if (opened is not null)
        {
            var directory = Path.GetFullPath(Path.GetDirectoryName(opened)!);
            if (!Path.GetFileName(directory).StartsWith(".waraka-handoff-", StringComparison.Ordinal) || Path.GetDirectoryName(directory) != Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))) throw new InvalidOperationException();
            File.Delete(opened); Directory.Delete(directory);
        }
        if (Path.GetDirectoryName(root) != Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) || !Path.GetFileName(root).StartsWith("waraka-s8-production-", StringComparison.Ordinal)) throw new InvalidOperationException();
        Directory.Delete(root, true);
    }
}
