using NodaTime;

namespace App.Core.Security;

public sealed record SmimeOptions(bool Sign = false, bool Encrypt = false, string? CertificateThumbprint = null);
public sealed record SmimeCertificate(string Thumbprint, string DisplayName, string Email, Instant Expires);
public enum SmimeState { None, DecryptedUnsigned, Valid, RevocationUnknown, Untrusted, Invalid, IdentityMismatch, Unavailable, CannotDecrypt }
public interface ISmimeService
{
    bool IsSupported { get; }
    Task<IReadOnlyList<SmimeCertificate>> ListAsync(long accountId, CancellationToken token = default);
    Task ImportAsync(long accountId, byte[] bundle, char[] password, CancellationToken token = default);
    Task<byte[]> ProtectDraftAsync(long accountId, byte[] raw, string certificateThumbprint, CancellationToken token = default);
    Task<byte[]> ProtectAsync(long accountId, byte[] raw, SmimeOptions options, CancellationToken token = default);
}
