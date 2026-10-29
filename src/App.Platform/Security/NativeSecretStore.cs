using App.Core.Security;

namespace App.Platform.Security;

public static class NativeSecretStore
{
    public static ISecretStore Create() => OperatingSystem.IsWindows() ? new WindowsCredentialStore()
        : OperatingSystem.IsMacOS() ? new MacKeychainSecretStore()
        : OperatingSystem.IsLinux() ? new LinuxSecretServiceStore()
        : throw new PlatformNotSupportedException("Native secret storage is unavailable on this platform.");
}
