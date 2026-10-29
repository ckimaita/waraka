using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using App.Core.Security;

namespace App.Platform.Security;

// Native Keychain Services keeps secrets out of command arguments, standard streams, and files.
public sealed class MacKeychainSecretStore : ISecretStore
{
    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const int NotFound = -25300, Duplicate = -25299;
    private static readonly byte[] Service = Encoding.UTF8.GetBytes("com.byte10.waraka.secret");
    [DllImport(Security)] private static extern int SecKeychainAddGenericPassword(IntPtr keychain, uint serviceLength, byte[] service, uint accountLength, byte[] account, uint passwordLength, byte[] password, out IntPtr item);
    [DllImport(Security)] private static extern int SecKeychainFindGenericPassword(IntPtr keychain, uint serviceLength, byte[] service, uint accountLength, byte[] account, out uint length, out IntPtr data, out IntPtr item);
    [DllImport(Security)] private static extern int SecKeychainItemModifyAttributesAndData(IntPtr item, IntPtr attributes, uint length, byte[] data);
    [DllImport(Security)] private static extern int SecKeychainItemFreeContent(IntPtr attributes, IntPtr data);
    [DllImport(Security)] private static extern int SecKeychainItemDelete(IntPtr item);
    [DllImport(CoreFoundation)] private static extern void CFRelease(IntPtr value);

    public Task SetAsync(string key, string secret, CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        var account = Account(key); ArgumentNullException.ThrowIfNull(secret); var data = Encoding.UTF8.GetBytes(secret);
        IntPtr item = IntPtr.Zero, oldData = IntPtr.Zero;
        try
        {
            var status = SecKeychainAddGenericPassword(IntPtr.Zero, (uint)Service.Length, Service, (uint)account.Length, account, (uint)data.Length, data, out item);
            if (status == Duplicate)
            {
                if (item != IntPtr.Zero) CFRelease(item); item = IntPtr.Zero;
                Check(SecKeychainFindGenericPassword(IntPtr.Zero, (uint)Service.Length, Service, (uint)account.Length, account, out _, out oldData, out item));
                Check(SecKeychainItemModifyAttributesAndData(item, IntPtr.Zero, (uint)data.Length, data));
            }
            else Check(status);
        }
        finally { if (oldData != IntPtr.Zero) SecKeychainItemFreeContent(IntPtr.Zero, oldData); if (item != IntPtr.Zero) CFRelease(item); CryptographicOperations.ZeroMemory(data); }
    }, cancellationToken);

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        var account = Account(key); IntPtr item = IntPtr.Zero, data = IntPtr.Zero;
        try
        {
            var status = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)Service.Length, Service, (uint)account.Length, account, out var length, out data, out item);
            if (status == NotFound) return null; Check(status);
            var bytes = new byte[length];
            try { Marshal.Copy(data, bytes, 0, bytes.Length); return Encoding.UTF8.GetString(bytes); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        finally { if (data != IntPtr.Zero) SecKeychainItemFreeContent(IntPtr.Zero, data); if (item != IntPtr.Zero) CFRelease(item); }
    }, cancellationToken);

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        var account = Account(key); IntPtr item = IntPtr.Zero, data = IntPtr.Zero;
        try
        {
            var status = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)Service.Length, Service, (uint)account.Length, account, out _, out data, out item);
            if (status == NotFound) return; Check(status); Check(SecKeychainItemDelete(item));
        }
        finally { if (data != IntPtr.Zero) SecKeychainItemFreeContent(IntPtr.Zero, data); if (item != IntPtr.Zero) CFRelease(item); }
    }, cancellationToken);

    private static byte[] Account(string key)
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
        ArgumentException.ThrowIfNullOrWhiteSpace(key); if (key.Contains('\0')) throw new ArgumentException("Invalid secret reference.");
        return Encoding.UTF8.GetBytes(key);
    }
    private static void Check(int status) { if (status != 0) throw new InvalidOperationException($"Native keychain operation failed ({status})."); }
}
