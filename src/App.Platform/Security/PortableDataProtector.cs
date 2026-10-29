namespace App.Platform.Security;

// Retained only to fail closed for legacy callers; never derives a predictable encryption key.
public sealed class PortableDataProtector : IDataProtector
{
    public byte[] Protect(byte[] userData) => throw new PlatformNotSupportedException("Native secret storage is required.");
    public byte[] Unprotect(byte[] encryptedData) => throw new PlatformNotSupportedException("Native secret storage is required.");
}
