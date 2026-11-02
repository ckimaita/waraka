using System.Diagnostics;
using System.Reflection;
using System.Text.Json;

namespace App.AttachmentHandoffSpike;

internal static class Program
{
    private static readonly JsonSerializerOptions ReportOptions = new() { WriteIndented = true };
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--production", "--desktop-executable", var desktop, "--report", var productionReport])
            return ProductionHandoffProbe.RunAsync(Path.GetFullPath(desktop), productionReport).GetAwaiter().GetResult();
        // Worker creates its own fixture. No mailbox, URL or arbitrary attachment path accepted.
        if (args is ["--native-worker", var fixture, var workerToken] && Guid.TryParseExact(workerToken, "N", out _)) return Worker(fixture, workerToken);
        if (args is not ["--synthetic", "--report", var report]) return 2;
        if (!OperatingSystem.IsWindows())
        {
            File.WriteAllText(report, JsonSerializer.Serialize(new { nativeSupported = false, syntheticOnly = true, actualLaunches = 0 }));
            return 2;
        }
        var results = new List<object>();
        var failed = false;
        foreach (var fixtureName in new[] { "text", "pdf", "png", "script", "missing-origin", "changed", "deleted", "timeout" })
        {
            var token = Guid.NewGuid().ToString("N");
            var directory = FixtureDirectory(token);
            var start = new ProcessStartInfo(Environment.ProcessPath ?? throw new InvalidOperationException()) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            if (Path.GetFileNameWithoutExtension(Environment.ProcessPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
            start.ArgumentList.Add("--native-worker"); start.ArgumentList.Add(fixtureName);
            start.ArgumentList.Add(token);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(fixtureName == "timeout" ? 500 : 20_000))
            {
                process.Kill(true); process.WaitForExit();
                results.Add(new { fixture = fixtureName, timedOut = true });
                failed |= fixtureName != "timeout";
            }
            else
            {
                var value = output.GetAwaiter().GetResult();
                results.Add(new { fixture = fixtureName, exitCode = process.ExitCode, result = string.IsNullOrWhiteSpace(value) ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(value) });
                failed |= process.ExitCode != 0 || fixtureName == "timeout";
            }
            _ = errors.GetAwaiter().GetResult(); // Do not emit native diagnostics that could contain paths.
            // Resolve and validate exactly the generated fixture directory before recursive cleanup.
            var resolved = Path.GetFullPath(directory);
            if (!string.Equals(resolved, FixtureDirectory(token), StringComparison.Ordinal)) throw new InvalidOperationException();
            if (Directory.Exists(resolved)) Directory.Delete(resolved, true);
            if (Directory.Exists(resolved)) throw new IOException("Synthetic fixture cleanup failed.");
        }
        File.WriteAllText(report, JsonSerializer.Serialize(new { os = System.Runtime.InteropServices.RuntimeInformation.OSDescription, architecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(), syntheticOnly = true, actualLaunches = 0, workerDirectoriesRemoved = true, failed, results }, ReportOptions));
        return failed ? 1 : 0;
    }

    private static string FixtureDirectory(string token) => Path.GetFullPath(Path.Combine(Path.GetTempPath(), "waraka-s8-" + token));

    private static void RemoveFixtureDirectory(string directory, string token)
    {
        if (!string.Equals(Path.GetFullPath(directory), FixtureDirectory(token), StringComparison.Ordinal)) throw new InvalidOperationException();
        Directory.Delete(directory, true);
    }

    private static int Worker(string fixture, string token)
    {
        if (!OperatingSystem.IsWindows()) { Console.Write(JsonSerializer.Serialize(new { unavailable = true })); return 0; }
        var directory = FixtureDirectory(token);
        Directory.CreateDirectory(directory);
        try
        {
            var (name, mime, bytes) = fixture switch
            {
                "text" or "missing-origin" or "changed" or "deleted" or "timeout" => ("sample.txt", "text/plain", "Synthetic S8 attachment.\n"u8.ToArray()),
                "pdf" => ("sample.pdf", "application/pdf", "%PDF-1.4\n%Synthetic header fixture only\n%%EOF\n"u8.ToArray()),
                "png" => ("sample.png", "image/png", Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=")),
                "script" => ("sample.cmd", "application/octet-stream", "@REM inert S8 fixture; never executed\r\n"u8.ToArray()),
                _ => throw new ArgumentException("Unknown synthetic fixture")
            };
            var path = Path.Combine(directory, name); File.WriteAllBytes(path, bytes);
            if (fixture == "timeout") Thread.Sleep(60_000); // Deliberate worker hang exercises parent kill/cleanup, never native execution.
            var category = HandoffPolicy.Classify(name, mime, bytes);
            var native = WindowsAttachmentProbe.Check(path);
            if (fixture is "missing-origin" or "changed" or "deleted")
            {
                if (fixture == "missing-origin") File.Delete(path + ":Zone.Identifier");
                if (fixture == "changed") File.WriteAllText(path, "changed synthetic content");
                if (fixture == "deleted") File.Delete(path);
                var origin = File.Exists(path + ":Zone.Identifier");
                var unchanged = File.Exists(path) && HandoffPolicy.SameContent(System.Security.Cryptography.SHA256.HashData(bytes), File.ReadAllBytes(path));
                // A native rejection remains a rejection even when content/evidence later disappear.
                var state = unchanged && origin ? NativeState.Protected : NativeState.Unavailable;
                if (native.State == NativeState.Rejected) state = NativeState.Rejected;
                native = native with { State = state, OriginPresent = origin, ContentUnchanged = unchanged };
                if (HandoffPolicy.Decide(true, category, native.State) != HandoffDecision.Block) return 1;
            }
            Console.Write(JsonSerializer.Serialize(new { category = category.ToString(), native, open = HandoffPolicy.Decide(true, category, native.State).ToString(), save = HandoffPolicy.Decide(false, category, native.State).ToString() }));
            return 0;
        }
        finally
        {
            // Only this worker's freshly generated directory is removed; no caller-supplied path.
            RemoveFixtureDirectory(directory, token);
        }
    }
}
