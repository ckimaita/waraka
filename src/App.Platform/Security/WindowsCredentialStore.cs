using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using App.Core.Security;

namespace App.Platform.Security;

public sealed class WindowsCredentialStore : ISecretStore
{
    private const uint Generic = 1;
    private const int NotFound = 1168;
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags, Type;
        public string TargetName;
        public string? Comment;
        public long LastWritten;
        public uint BlobSize;
        public IntPtr Blob;
        public uint Persist, AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias, UserName;
    }
    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool Write(ref Credential credential, uint flags);
    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool Read(string target, uint type, uint flags, out IntPtr credential);
    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool Delete(string target, uint type, uint flags);
    [DllImport("advapi32.dll", EntryPoint = "CredFree")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void Free(IntPtr credential);

    public Task SetAsync(string key, string secret, CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        var target = Target(key);
        ArgumentNullException.ThrowIfNull(secret);
        var bytes = Encoding.UTF8.GetBytes(secret);
        if (bytes.Length > 2560) throw new ArgumentException("Secret exceeds native credential capacity.", nameof(secret));
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            var credential = new Credential
            {
                Type = Generic,
                TargetName = target,
                UserName = "Waraka",
                Blob = handle.AddrOfPinnedObject(),
                BlobSize = (uint)bytes.Length,
                Persist = 2
            };
            if (!Write(ref credential, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally { handle.Free(); CryptographicOperations.ZeroMemory(bytes); }
    }, cancellationToken);

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        if (!Read(Target(key), Generic, 0, out var pointer))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == NotFound) return null;
            throw new Win32Exception(error);
        }
        try
        {
            var credential = Marshal.PtrToStructure<Credential>(pointer);
            var bytes = new byte[credential.BlobSize];
            try { Marshal.Copy(credential.Blob, bytes, 0, bytes.Length); return Encoding.UTF8.GetString(bytes); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        finally { Free(pointer); }
    }, cancellationToken);

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        if (!Delete(Target(key), Generic, 0))
        {
            var error = Marshal.GetLastWin32Error();
            if (error != NotFound) throw new Win32Exception(error);
        }
    }, cancellationToken);

    private static string Target(string key)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.Contains('\0') || key.Length > 1000) throw new ArgumentException("Invalid secret reference.", nameof(key));
        return "com.byte10.waraka/" + key;
    }
}
