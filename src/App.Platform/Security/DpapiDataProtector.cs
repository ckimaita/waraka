using System.ComponentModel;
using System.Runtime.InteropServices;

namespace App.Platform.Security;

public sealed class DpapiDataProtector : IDataProtector
{
    [StructLayout(LayoutKind.Sequential)]
    private struct DATA_BLOB
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CryptProtectData(
        ref DATA_BLOB pDataIn,
        string? szDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        ref DATA_BLOB pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CryptUnprotectData(
        ref DATA_BLOB pDataIn,
        IntPtr ppszDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        ref DATA_BLOB pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    public byte[] Protect(byte[] userData)
    {
        ArgumentNullException.ThrowIfNull(userData);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("OS-native DPAPI credential protection is only supported on Windows.");
        }

        if (userData.Length == 0)
        {
            return [];
        }

        var handle = GCHandle.Alloc(userData, GCHandleType.Pinned);
        try
        {
            var inBlob = new DATA_BLOB
            {
                cbData = userData.Length,
                pbData = handle.AddrOfPinnedObject()
            };
            var outBlob = new DATA_BLOB();

            if (!CryptProtectData(ref inBlob, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref outBlob))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CryptProtectData failed.");
            }

            try
            {
                var result = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
                return result;
            }
            finally
            {
                LocalFree(outBlob.pbData);
            }
        }
        finally
        {
            handle.Free();
        }
    }

    public byte[] Unprotect(byte[] encryptedData)
    {
        ArgumentNullException.ThrowIfNull(encryptedData);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("OS-native DPAPI credential protection is only supported on Windows.");
        }

        if (encryptedData.Length == 0)
        {
            return [];
        }

        var handle = GCHandle.Alloc(encryptedData, GCHandleType.Pinned);
        try
        {
            var inBlob = new DATA_BLOB
            {
                cbData = encryptedData.Length,
                pbData = handle.AddrOfPinnedObject()
            };
            var outBlob = new DATA_BLOB();

            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref outBlob))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CryptUnprotectData failed.");
            }

            try
            {
                var result = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
                return result;
            }
            finally
            {
                LocalFree(outBlob.pbData);
            }
        }
        finally
        {
            handle.Free();
        }
    }
}
