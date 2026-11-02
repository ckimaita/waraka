using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using App.ImageIsolationSpike;

if (!OperatingSystem.IsWindows()) return 2;
if (args is ["--child-noop"]) return 0;
if (args is ["--restricted-cpu"]) { while (true) Thread.SpinWait(1000000); }
if (args is ["--restricted-memory"])
{
    try { var memory = GC.AllocateUninitializedArray<byte>(384 * 1024 * 1024); memory.AsSpan().Fill(1); GC.KeepAlive(memory); return 1; }
    catch (OutOfMemoryException) { return 123; }
}
if (args is ["--restricted-abort"]) return 99;
if (args is ["--restricted-wait", var ready]) { await File.WriteAllTextAsync(ready, "ready"); Thread.Sleep(60_000); return 1; }
if (args is ["--restricted-decode", var workerImageInput, var workerImageOutput])
{
    var bytes = await File.ReadAllBytesAsync(workerImageInput);
    var thumbnail = await new App.Imaging.ImageThumbnailer().CreateAsync(bytes, bytes.AsSpan().StartsWith(new byte[] { 255, 216, 255 }) ? "image/jpeg" : "image/png");
    if (thumbnail is null || thumbnail.Length > 1_048_576) return 1;
    await File.WriteAllBytesAsync(workerImageOutput, thumbnail); return 0;
}
if (args is ["--restricted-probe", var secret, var outside, var report, var port])
{
    try
    {
        var readDenied = false; var writeDenied = false; var processDenied = false; var networkDenied = false;
        try { _ = File.ReadAllText(secret); } catch (UnauthorizedAccessException) { readDenied = true; }
        try { File.WriteAllText(outside, "must not be written"); } catch (UnauthorizedAccessException) { writeDenied = true; }
        try { using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--child-noop") { UseShellExecute = false, CreateNoWindow = true }); child?.WaitForExit(2000); }
        catch (Win32Exception error) when (error.NativeErrorCode is 5 or 1816) { processDenied = true; }
        try { using var socket = new TcpClient(); await socket.ConnectAsync(IPAddress.Loopback, int.Parse(port, System.Globalization.CultureInfo.InvariantCulture)).WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (SocketException error) when (error.SocketErrorCode == SocketError.AccessDenied) { networkDenied = true; }
        catch (TimeoutException) { networkDenied = true; }
        await File.WriteAllTextAsync(report, JsonSerializer.Serialize(new { readDenied, writeDenied, processDenied, networkDenied }));
        return readDenied && writeDenied && processDenied && networkDenied ? 0 : 1;
    }
    catch (Exception error)
    {
        try { await File.WriteAllTextAsync(report, JsonSerializer.Serialize(new { probeFailed = true, errorType = error.GetType().Name, errorCode = error.HResult })); }
        catch { }
        return 1;
    }

}
if (args is not ["--synthetic", "--report", var reportPath]) return 2;
var root = Path.Combine(Path.GetTempPath(), "waraka-s10-" + Guid.NewGuid().ToString("N"));
var profile = "Byte10.Waraka.S10." + Guid.NewGuid().ToString("N");
IntPtr sid = IntPtr.Zero; var created = false; var profileRemoved = false; object? result = null;
try
{
    var hr = NativeSandbox.CreateAppContainerProfile(profile, "Waraka synthetic S10 probe", "Disposable synthetic security probe", IntPtr.Zero, 0, out sid);
    if (hr != 0) throw new Win32Exception(hr); created = true;
    using var identity = WindowsIdentity.GetCurrent(); var container = new SecurityIdentifier(sid);
    void DirectoryWithAccess(string path, FileSystemRights rights, bool inherit)
    {
        var security = new DirectorySecurity(); security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(container, rights, inherit ? InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit : InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(path).Create(security);
    }
    DirectoryWithAccess(root, FileSystemRights.Traverse, false);
    var payload = Path.Combine(root, "payload"); DirectoryWithAccess(payload, FileSystemRights.ReadAndExecute, true);
    var output = Path.Combine(root, "output"); DirectoryWithAccess(output, FileSystemRights.Modify, true);
    var assembly = typeof(NativeSandbox).Assembly.Location; var stem = Path.GetFileNameWithoutExtension(assembly);
    foreach (var source in Directory.EnumerateFiles(AppContext.BaseDirectory, "*", SearchOption.AllDirectories))
    {
        var relative = Path.GetRelativePath(AppContext.BaseDirectory, source);
        if (relative.StartsWith("runtimes" + Path.DirectorySeparatorChar, StringComparison.Ordinal) && !relative.StartsWith(Path.Combine("runtimes", "win-x64") + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;
        var destination = Path.Combine(payload, relative); Directory.CreateDirectory(Path.GetDirectoryName(destination)!); File.Copy(source, destination);
        var security = new FileSecurity(); security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(container, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
        new FileInfo(destination).SetAccessControl(security);
    }
    var privateFile = Path.Combine(root, "private-fixture.txt"); await File.WriteAllTextAsync(privateFile, "synthetic private content");
    var outsideFile = Path.Combine(root, "outside.txt"); var childReport = Path.Combine(output, "result.json");
    var executable = Path.Combine(payload, stem + ".exe");
    var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
    try
    {
        using (var control = new TcpClient())
        {
            await control.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
            using var accepted = await listener.AcceptTcpClientAsync();
        }
        var command = string.Join(" ", new[] { executable, "--restricted-probe", privateFile, outsideFile, childReport, ((IPEndPoint)listener.LocalEndpoint).Port.ToString(System.Globalization.CultureInfo.InvariantCulture) }.Select(value => "\"" + value + "\""));
        var exited = NativeSandbox.Run(executable, command, payload, sid);
        var child = File.Exists(childReport) && new FileInfo(childReport).Length <= 4096 ? JsonSerializer.Deserialize<JsonElement>(await File.ReadAllTextAsync(childReport)) : (JsonElement?)null;
        var cpu = NativeSandbox.Run(executable, "\"" + executable + "\" --restricted-cpu", payload, sid);
        var memory = NativeSandbox.Run(executable, "\"" + executable + "\" --restricted-memory", payload, sid);
        var abort = NativeSandbox.Run(executable, "\"" + executable + "\" --restricted-abort", payload, sid);
        var readyPath = Path.Combine(output, "waiting.txt");
        var waiting = NativeSandbox.Run(executable, "\"" + executable + "\" --restricted-wait \"" + readyPath + "\"", payload, sid, 1500);
        var imageInput = Path.Combine(payload, "fixture.png");
        using (var image = new ImageMagick.MagickImage(ImageMagick.MagickColors.Blue, 640, 480)) await File.WriteAllBytesAsync(imageInput, image.ToByteArray(ImageMagick.MagickFormat.Png));
        var imageOutput = Path.Combine(output, "thumbnail.png");
        var decoded = NativeSandbox.Run(executable, "\"" + executable + "\" --restricted-decode \"" + imageInput + "\" \"" + imageOutput + "\"", payload, sid);
        var decodedImage = File.Exists(imageOutput) && new FileInfo(imageOutput).Length <= 1_048_576 && (await File.ReadAllBytesAsync(imageOutput)).AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var jpegInput = Path.Combine(payload, "fixture.jpg");
        using (var image = new ImageMagick.MagickImage(ImageMagick.MagickColors.Blue, 640, 480)) await File.WriteAllBytesAsync(jpegInput, image.ToByteArray(ImageMagick.MagickFormat.Jpeg));
        File.Delete(imageOutput);
        var jpeg = NativeSandbox.Run(executable, "\"" + executable + "\" --restricted-decode \"" + jpegInput + "\" \"" + imageOutput + "\"", payload, sid);
        var jpegDecoded = jpeg.ExitCode == 0 && File.Exists(imageOutput);
        var malformedInput = Path.Combine(payload, "malformed.png"); await File.WriteAllBytesAsync(malformedInput, new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        File.Delete(imageOutput);
        var malformed = NativeSandbox.Run(executable, "\"" + executable + "\" --restricted-decode \"" + malformedInput + "\" \"" + imageOutput + "\"", payload, sid);
        var malformedRejected = malformed.ExitCode != 0 && !File.Exists(imageOutput);
        var recovery = NativeSandbox.Run(executable, "\"" + executable + "\" --restricted-decode \"" + imageInput + "\" \"" + imageOutput + "\"", payload, sid);
        result = new { syntheticOnly = true, exited.ExitCode, exited.TimedOut, child, networkPositiveControl = true, unexpectedWrite = File.Exists(outsideFile), unexpectedNetworkConnection = listener.Pending(), cpuExit = cpu.ExitCode, cpuTimedOut = cpu.TimedOut, memoryExit = memory.ExitCode, abortExit = abort.ExitCode, waitTimedOut = waiting.TimedOut, waitEntered = File.Exists(readyPath), decodeExit = decoded.ExitCode, decodedImage, jpegDecoded, malformedRejected, recoveryExit = recovery.ExitCode };
    }
    finally { listener.Stop(); }
}
catch (Exception error) when (error is Win32Exception or IOException or UnauthorizedAccessException) { result = new { syntheticOnly = true, setupFailed = true, errorCode = error.HResult, nativeError = error is Win32Exception native ? native.NativeErrorCode : 0, operation = error.Data["Operation"] }; }
finally
{
    if (created) profileRemoved = NativeSandbox.DeleteAppContainerProfile(profile) == 0;
    if (sid != IntPtr.Zero) _ = NativeSandbox.FreeSid(sid);
    var resolved = Path.GetFullPath(root);
    if (Path.GetDirectoryName(resolved) == Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) && Path.GetFileName(resolved).StartsWith("waraka-s10-", StringComparison.Ordinal) && Directory.Exists(resolved)) Directory.Delete(resolved, true);
}
using var resultDocument = JsonDocument.Parse(JsonSerializer.Serialize(result));
var r = resultDocument.RootElement;
var passed = profileRemoved && r.TryGetProperty("child", out var childResult) && childResult.ValueKind == JsonValueKind.Object &&
    new[] { "readDenied", "writeDenied", "processDenied", "networkDenied" }.All(name => childResult.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True) &&
    r.GetProperty("ExitCode").GetUInt32() == 0 && !r.GetProperty("TimedOut").GetBoolean() && !r.GetProperty("unexpectedWrite").GetBoolean() && !r.GetProperty("unexpectedNetworkConnection").GetBoolean() &&
    r.GetProperty("cpuExit").GetUInt32() != 0 && !r.GetProperty("cpuTimedOut").GetBoolean() && r.GetProperty("memoryExit").GetUInt32() == 123 && r.GetProperty("abortExit").GetUInt32() == 99 &&
    r.GetProperty("waitTimedOut").GetBoolean() && r.GetProperty("waitEntered").GetBoolean() && r.GetProperty("decodeExit").GetUInt32() == 0 && r.GetProperty("decodedImage").GetBoolean() &&
    r.GetProperty("jpegDecoded").GetBoolean() && r.GetProperty("malformedRejected").GetBoolean() && r.GetProperty("recoveryExit").GetUInt32() == 0;
await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(new { passed, result, profileRemoved }));
return passed ? 0 : 1;
