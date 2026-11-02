using System.Diagnostics;
using System.Text.Json;
using App.Core.Mail;

namespace App.Platform.Attachments;

public sealed class AttachmentProtectionWorker(string executable, string? entryAssembly = null) : IAttachmentProtection
{
    public async Task<AttachmentCategory> InspectOfficeAsync(string path, string mime, CancellationToken cancellationToken = default)
    {
        var result = await RunWorkerAsync(path, mime, cancellationToken);
        return result is { } value && Enum.IsDefined(typeof(AttachmentCategory), value) ? (AttachmentCategory)value : AttachmentCategory.Unknown;
    }
    public async Task<AttachmentProtection> CheckAsync(string path, CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows()) return AttachmentProtection.Unavailable;
        var result = await RunWorkerAsync(path, null, cancellationToken);
        return result is { } value && Enum.IsDefined(typeof(AttachmentProtection), value) ? (AttachmentProtection)value : AttachmentProtection.Unavailable;
    }
    private async Task<int?> RunWorkerAsync(string path, string? mime, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        if (entryAssembly is not null) start.ArgumentList.Add(entryAssembly);
        start.ArgumentList.Add(mime is null ? "--attachment-trust-worker" : "--attachment-inspect-worker");
        using var process = new Process { StartInfo = start };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            process.Start();
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(Path.GetFullPath(path)).AsMemory(), timeout.Token);
            if (mime is not null) await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(mime).AsMemory(), timeout.Token);
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            var value = await output; _ = await errors;
            if (process.ExitCode != 0 || value.Length > 64 || !int.TryParse(value, out var state)) return null;
            return state;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return null; }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception) { return null; }
        finally
        {
            try { if (process.Id != 0 && !process.HasExited) { process.Kill(true); await process.WaitForExitAsync(CancellationToken.None); } }
            catch (InvalidOperationException) { /* Process could not start or exited concurrently. */ }
        }
    }

    // Private process entry point: no app host, secrets, logging or launcher is initialized.
    public static int Run(bool inspectOffice = false)
    {
        try
        {
            var line = Console.ReadLine();
            if (line is null || line.Length > 8192 || (!inspectOffice && !OperatingSystem.IsWindows())) return 2;
            var path = JsonSerializer.Deserialize<string>(line);
            if (path is null || !Path.IsPathFullyQualified(path) || new FileInfo(path).Length > 104857600) return 2;
            var parent = Path.GetFileName(Path.GetDirectoryName(path));
            if (parent is null || !parent.StartsWith(".waraka-handoff-", StringComparison.Ordinal) || !Guid.TryParseExact(parent[16..], "N", out _)) return 2;
            if (inspectOffice)
            {
                var mimeLine = Console.ReadLine();
                if (mimeLine is null || mimeLine.Length > 1024) return 2;
                Console.Write((int)OfficePackageInspector.Inspect(path, JsonSerializer.Deserialize<string>(mimeLine) ?? ""));
            }
            else if (OperatingSystem.IsWindows()) Console.Write((int)WindowsAttachmentTrust.Check(path).State);
            return 0;
        }
        catch { return 2; } // Never emit paths, attachment names or native diagnostics.
    }
}
