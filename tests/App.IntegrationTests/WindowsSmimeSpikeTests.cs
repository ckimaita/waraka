using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MimeKit;
using MimeKit.Cryptography;
using NodaTime;

namespace App.IntegrationTests;

public sealed class WindowsSmimeFactAttribute : FactAttribute
{
    public WindowsSmimeFactAttribute()
    {
        if (!OperatingSystem.IsWindows()) Skip = "Windows native certificate-store spike.";
    }
}

public sealed class WindowsSmimeSpikeTests
{
    [WindowsSmimeFact]
    public void ImportedSoftwareKeySignsAndDecryptsThroughCurrentUserCertificateStore()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var rsa = RSA.Create(2048);
        var address = "waraka-spike-" + Guid.NewGuid().ToString("N") + "@example.test";
        var request = new CertificateRequest("CN=Waraka isolated S3 fixture,E=" + address, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.DigitalSignature | System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.4") }, true));
        var san = new SubjectAlternativeNameBuilder(); san.AddEmailAddress(address); request.CertificateExtensions.Add(san.Build());
        var now = SystemClock.Instance.GetCurrentInstant();
        using var certificate = request.CreateSelfSigned(now.Minus(Duration.FromMinutes(1)).ToDateTimeOffset(), now.Plus(Duration.FromDays(1)).ToDateTimeOffset());
        var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var bundle = certificate.Export(X509ContentType.Pkcs12, password);
        using var context = new WindowsSecureMimeContext(StoreLocation.CurrentUser);
        try
        {
            using (var input = new MemoryStream(bundle)) context.Import(input, password, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet);
            var mailbox = MailboxAddress.Parse(address);
            Assert.True(context.CanSign(mailbox)); Assert.True(context.CanEncrypt(mailbox));
            using var text = new TextPart("plain") { Text = "isolated S3 fixture" };
            using var signed = MultipartSigned.Create(context, mailbox, DigestAlgorithm.Sha256, text);
            var signatures = signed.Verify(context);
            var signature = Assert.IsType<WindowsSecureMimeDigitalSignature>(Assert.Single(signatures));
            // A valid signature from our untrusted fixture must not become a trusted identity.
            Assert.Throws<DigitalSignatureVerifyException>(() => signature.Verify());
            var untrustedSignature = Assert.IsType<WindowsSecureMimeDigitalSignature>(Assert.Single(signed.Verify(context)));
            Assert.True(untrustedSignature.Verify(true));
            using var encrypted = ApplicationPkcs7Mime.Encrypt(context, new[] { mailbox }, text);
            using var decrypted = encrypted.Decrypt(context);
            Assert.Equal(text.Text, Assert.IsType<TextPart>(decrypted).Text);
            // Self-signed test material is never installed into a trusted root store.
            using var chain = new X509Chain(); chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            Assert.False(chain.Build(certificate));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bundle);
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser); store.Open(OpenFlags.ReadWrite);
            foreach (var imported in store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, false))
            {
                using (imported)
                using (var key = imported.GetRSAPrivateKey())
                {
                    store.Remove(imported);
                    if (key is RSACng cng) cng.Key.Delete();
                    else if (key is RSACryptoServiceProvider csp) csp.PersistKeyInCsp = false;
                }
            }
        }
    }
}
