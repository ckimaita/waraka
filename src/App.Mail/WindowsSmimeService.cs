using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using App.Core.Security;
using App.Core.Time;
using App.Data.Repositories;
using MimeKit;
using MimeKit.Cryptography;
using NodaTime;

namespace App.Mail;

/// <summary>Windows software keys stay in CurrentUser/My. Never installs trust roots or retrieves certificates online.</summary>
public sealed class WindowsSmimeService(AccountRepository accounts, IAppClock clock) : ISmimeService
{
    public bool IsSupported => OperatingSystem.IsWindows();
    private const string EmailProtection = "1.3.6.1.5.5.7.3.4";
    private static bool Matches(X509Certificate2 certificate, string email, bool signing = true) =>
        string.Equals(certificate.GetNameInfo(X509NameType.EmailName, false), email, StringComparison.OrdinalIgnoreCase)
        && certificate.Extensions.OfType<X509BasicConstraintsExtension>().All(e => !e.CertificateAuthority)
        && certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().All(e => e.EnhancedKeyUsages.Cast<Oid>().Any(o => o.Value == EmailProtection))
        && (!signing || certificate.Extensions.OfType<X509KeyUsageExtension>().All(e => (e.KeyUsages & (System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.DigitalSignature | System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.NonRepudiation)) != 0));
    private static void RequireWindows() { if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("SmimeUnavailable"); }
    public Task<IReadOnlyList<SmimeCertificate>> ListAsync(long accountId, CancellationToken token = default) => Task.Run<IReadOnlyList<SmimeCertificate>>(async () =>
    {
        RequireWindows();
        var account = await accounts.GetByIdAsync(accountId, token) ?? throw new ArgumentException("ComposeAccountRequired");
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser); store.Open(OpenFlags.ReadOnly);
        var result = new List<SmimeCertificate>();
        foreach (var certificate in store.Certificates)
            using (certificate)
                if (certificate.HasPrivateKey && Matches(certificate, account.Email, false))
                    result.Add(new(certificate.Thumbprint, certificate.GetNameInfo(X509NameType.SimpleName, false), account.Email, Instant.FromDateTimeUtc(certificate.NotAfter.ToUniversalTime())));
        return result.OrderByDescending(c => c.Expires).ToArray();
    }, token);
    public Task ImportAsync(long accountId, byte[] bundle, char[] password, CancellationToken token = default) => Task.Run(async () =>
    {
        RequireWindows();
        if (bundle.Length is 0 or > 4 * 1024 * 1024) throw new ArgumentException("SmimeImportFailed");
        var account = await accounts.GetByIdAsync(accountId, token) ?? throw new ArgumentException("ComposeAccountRequired");
        // Validate ephemerally before persisting any key. Platform loader defaults bound PKCS#12 work.
        using var checkedCertificate = X509CertificateLoader.LoadPkcs12(bundle.AsSpan(), password.AsSpan(), X509KeyStorageFlags.EphemeralKeySet);
        if (!checkedCertificate.HasPrivateKey || !Matches(checkedCertificate, account.Email, false)) throw new ArgumentException("SmimeCertificateMismatch");
        token.ThrowIfCancellationRequested();
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser); store.Open(OpenFlags.ReadWrite);
        var existing = store.Certificates.Find(X509FindType.FindByThumbprint, checkedCertificate.Thumbprint, false);
        try { if (existing.Cast<X509Certificate2>().Any(c => c.HasPrivateKey)) return; }
        finally { foreach (var certificate in existing) certificate.Dispose(); }
        using var imported = X509CertificateLoader.LoadPkcs12(bundle.AsSpan(), password.AsSpan(), X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet);
        store.Add(imported);
    });
    public Task<byte[]> ProtectDraftAsync(long accountId, byte[] raw, string certificateThumbprint, CancellationToken token = default) => Task.Run(async () =>
    {
        RequireWindows();
        var account = await accounts.GetByIdAsync(accountId, token) ?? throw new ArgumentException("ComposeAccountRequired");
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser); store.Open(OpenFlags.ReadOnly);
        var found = store.Certificates.Find(X509FindType.FindByThumbprint, certificateThumbprint, false);
        try
        {
            var now = clock.GetCurrentInstant();
            var certificate = found.Cast<X509Certificate2>().FirstOrDefault(c => c.HasPrivateKey && Matches(c, account.Email, false)
                && now >= Instant.FromDateTimeUtc(c.NotBefore.ToUniversalTime()) && now <= Instant.FromDateTimeUtc(c.NotAfter.ToUniversalTime())
                && c.Extensions.OfType<X509KeyUsageExtension>().All(e => (e.KeyUsages & (System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.KeyEncipherment | System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.KeyAgreement)) != 0));
            if (certificate is null) throw new ArgumentException("SmimeCertificateRequired");
            using var message = await MimeMessage.LoadAsync(new MemoryStream(raw), token);
            using var context = new OfflineSigningContext();
            message.Body = ApplicationPkcs7Mime.Encrypt(context, new CmsRecipientCollection { new(certificate) }, message.Body ?? throw new InvalidDataException(), token);
            var format = FormatOptions.Default.Clone(); format.HiddenHeaders.Remove(HeaderId.Bcc);
            using var output = new Rendering.BoundedMemoryStream(50 * 1024 * 1024); await message.WriteToAsync(format, output, token); return output.ToArray();
        }
        finally { foreach (var certificate in found) certificate.Dispose(); }
    }, token);
    public Task<byte[]> ProtectAsync(long accountId, byte[] raw, SmimeOptions options, CancellationToken token = default) => Task.Run(async () =>
    {
        RequireWindows();
        var account = await accounts.GetByIdAsync(accountId, token) ?? throw new ArgumentException("ComposeAccountRequired");
        using var message = await MimeMessage.LoadAsync(new MemoryStream(raw), token);
        using var context = new OfflineSigningContext();
        if (options.Sign)
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser); store.Open(OpenFlags.ReadOnly);
            var found = store.Certificates.Find(X509FindType.FindByThumbprint, options.CertificateThumbprint ?? "", false);
            try
            {
                var certificate = found.Cast<X509Certificate2>().FirstOrDefault(c => c.HasPrivateKey && Matches(c, account.Email));
                var now = clock.GetCurrentInstant();
                if (certificate is null || now < Instant.FromDateTimeUtc(certificate.NotBefore.ToUniversalTime()) || now > Instant.FromDateTimeUtc(certificate.NotAfter.ToUniversalTime())) throw new ArgumentException("SmimeCertificateRequired");
                var signer = new SecureMailboxAddress("", account.Email, certificate.Thumbprint);
                message.Body = MultipartSigned.Create(context, signer, DigestAlgorithm.Sha256, message.Body ?? throw new InvalidDataException("Message body missing."), token);
            }
            finally { foreach (var certificate in found) certificate.Dispose(); }
        }
        if (options.Encrypt)
        {
            // Include the sender so the Sent copy remains decryptable. Never silently omit a recipient.
            var recipients = message.To.Mailboxes.Concat(message.Cc.Mailboxes).Concat(message.Bcc.Mailboxes).Concat(message.From.Mailboxes).DistinctBy(m => m.Address, StringComparer.OrdinalIgnoreCase).ToArray();
            if (recipients.Length == 0) throw new ArgumentException("SmimeRecipientCertificateRequired");
            var cms = new CmsRecipientCollection();
            using var personal = new X509Store(StoreName.My, StoreLocation.CurrentUser); personal.Open(OpenFlags.ReadOnly);
            using var addressBook = new X509Store(StoreName.AddressBook, StoreLocation.CurrentUser); addressBook.Open(OpenFlags.ReadOnly);
            var available = personal.Certificates.Cast<X509Certificate2>().Concat(addressBook.Certificates.Cast<X509Certificate2>()).ToArray();
            try
            {
                foreach (var recipient in recipients)
                {
                    var now = clock.GetCurrentInstant();
                    var own = recipient.Address.Equals(account.Email, StringComparison.OrdinalIgnoreCase);
                    var certificate = available.OrderByDescending(c => c.NotAfter).FirstOrDefault(c =>
                        Matches(c, recipient.Address, false) && (!own || c.HasPrivateKey)
                        && now >= Instant.FromDateTimeUtc(c.NotBefore.ToUniversalTime()) && now <= Instant.FromDateTimeUtc(c.NotAfter.ToUniversalTime())
                        && c.Extensions.OfType<X509KeyUsageExtension>().All(e => (e.KeyUsages & (System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.KeyEncipherment | System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.KeyAgreement)) != 0)
                        && (own || IsTrustedOffline(c)));
                    if (certificate is null) throw new ArgumentException("SmimeRecipientCertificateRequired");
                    cms.Add(new CmsRecipient(certificate));
                }
                message.Body = ApplicationPkcs7Mime.Encrypt(context, cms, message.Body ?? throw new InvalidDataException("Message body missing."), token);
            }
            finally { foreach (var certificate in available) certificate.Dispose(); }
        }
        var format = FormatOptions.Default.Clone(); format.HiddenHeaders.Remove(HeaderId.Bcc);
        using var output = new Rendering.BoundedMemoryStream(50 * 1024 * 1024); await message.WriteToAsync(format, output, token); return output.ToArray();
    }, token);

    private sealed class OfflineSigningContext() : WindowsSecureMimeContext(StoreLocation.CurrentUser)
    {
        protected override System.Security.Cryptography.Pkcs.CmsSigner GetCmsSigner(MailboxAddress mailbox, DigestAlgorithm digestAlgo)
        {
            var signer = base.GetCmsSigner(mailbox, digestAlgo);
            // Do not build/download an issuer chain during signing. Recipients use their local trust stores.
            signer.IncludeOption = X509IncludeOption.EndCertOnly;
            return signer;
        }
    }
    private static bool IsTrustedOffline(X509Certificate2 certificate)
    {
        using var chain = new X509Chain(); chain.ChainPolicy.DisableCertificateDownloads = true;
        chain.ChainPolicy.RevocationMode = X509RevocationMode.Offline;
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid(EmailProtection));
        return chain.Build(certificate);
    }
    internal static SmimeState Inspect(MimeMessage message, CancellationToken token) => Inspect(message, token, out _);
    internal static SmimeState Inspect(MimeMessage message, CancellationToken token, out bool wasEncrypted)
    {
        wasEncrypted = message.Body is ApplicationPkcs7Mime { SecureMimeType: SecureMimeType.EnvelopedData };
        if (message.Body is not (MultipartSigned or ApplicationPkcs7Mime)) return SmimeState.None;
        if (!OperatingSystem.IsWindows()) return SmimeState.Unavailable;
        if (message.Body is MultipartSigned candidate)
        {
            var protocol = candidate.ContentType.Parameters["protocol"];
            if (!string.Equals(protocol, "application/pkcs7-signature", StringComparison.OrdinalIgnoreCase) && !string.Equals(protocol, "application/x-pkcs7-signature", StringComparison.OrdinalIgnoreCase)) return SmimeState.Unavailable;
        }
        using var context = new OfflineSigningContext();
        var state = SmimeState.None;
        try
        {
            for (var depth = 0; depth < 4; depth++)
            {
                token.ThrowIfCancellationRequested();
                using var previous = message.Body is MultipartSigned or ApplicationPkcs7Mime ? message.Body : null;
                if (message.Body is ApplicationPkcs7Mime { SecureMimeType: SecureMimeType.EnvelopedData } encrypted)
                {
                    wasEncrypted = true;
                    try { message.Body = encrypted.Decrypt(context, token); if (state == SmimeState.None) state = SmimeState.DecryptedUnsigned; }
                    catch (Exception error) when (error is not OperationCanceledException) { return SmimeState.CannotDecrypt; }
                    continue;
                }
                DigitalSignatureCollection signatures;
                if (message.Body is MultipartSigned signed)
                {
                    signatures = signed.Verify(context, token);
                    var extracted = signed[0]; signed.RemoveAt(0); message.Body = extracted;
                }
                else if (message.Body is ApplicationPkcs7Mime { SecureMimeType: SecureMimeType.SignedData } opaque)
                {
                    signatures = opaque.Verify(context, out var extracted, token); message.Body = extracted;
                }
                else return message.Body is ApplicationPkcs7Mime ? SmimeState.Unavailable : state;
                if (signatures.Count == 0) return SmimeState.Invalid;
                foreach (var signature in signatures)
                {
                    if (signature.DigestAlgorithm is not (DigestAlgorithm.Sha256 or DigestAlgorithm.Sha384 or DigestAlgorithm.Sha512)) return SmimeState.Invalid;
                    if (!signature.Verify(true)) return SmimeState.Invalid;
                    if (signature.SignerCertificate is not WindowsSecureMimeDigitalCertificate signer) return SmimeState.Untrusted;
                    var certificate = signer.Certificate;
                    var sender = message.From.Mailboxes.ToArray();
                    if (sender.Length != 1 || !Matches(certificate, sender[0].Address)) return SmimeState.IdentityMismatch;
                    using var chain = new X509Chain();
                    chain.ChainPolicy.DisableCertificateDownloads = true;
                    chain.ChainPolicy.RevocationMode = X509RevocationMode.Offline;
                    chain.ChainPolicy.ApplicationPolicy.Add(new Oid(EmailProtection));
                    var trusted = chain.Build(certificate);
                    var flags = chain.ChainStatus.Aggregate(X509ChainStatusFlags.NoError, (value, item) => value | item.Status);
                    var unknownOnly = (flags & ~(X509ChainStatusFlags.RevocationStatusUnknown | X509ChainStatusFlags.OfflineRevocation)) == 0;
                    var current = SmimeState.Untrusted;
                    if (trusted) current = SmimeState.Valid;
                    else if (unknownOnly) current = SmimeState.RevocationUnknown;
                    if (state == SmimeState.None || (int)current > (int)state) state = current;
                }
            }
            return SmimeState.Invalid;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        { return SmimeState.Invalid; }
    }
}
