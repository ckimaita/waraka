using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using App.Core.Security;
using App.Core.Mail;
using App.Core.Time;
using App.Data;
using App.Data.Repositories;
using App.Data.Sqlite;
using App.Mail;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using MimeKit.Cryptography;
using NodaTime;

namespace App.IntegrationTests;

public sealed class WindowsSmimeServiceTests
{
    [WindowsSmimeFact]
    public async Task PersonalImportSignEncryptInspectAndWrongIdentityFailClosed()
    {
        if (!OperatingSystem.IsWindows()) return;
        var directory = Path.Combine(Path.GetTempPath(), "waraka-smime-" + Guid.NewGuid().ToString("N"));
        var collection = new ServiceCollection(); collection.AddMailtreeData(Path.Combine(directory, "waraka.db"));
        await using var services = collection.BuildServiceProvider();
        await services.GetRequiredService<SqliteDatabase>().InitializeAsync();
        var accounts = services.GetRequiredService<AccountRepository>();
        var address = "waraka-smime-" + Guid.NewGuid().ToString("N") + "@example.test";
        var account = await accounts.AddAsync("Fixture", "imap", address, "{}", "fixture", "{}");
        var other = await accounts.AddAsync("Other", "imap", "other@example.test", "{}", "other", "{}");
        await using var networkTrap = new CertificateNetworkTrap();
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=Isolated Waraka fixture,E=" + address, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.4") }, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.DigitalSignature | System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.KeyEncipherment, true));
        var names = new SubjectAlternativeNameBuilder(); names.AddEmailAddress(address); request.CertificateExtensions.Add(names.Build());
        var now = SystemClock.Instance.GetCurrentInstant();
        request.CertificateExtensions.Add(new X509AuthorityInformationAccessExtension([networkTrap.Url + "ocsp"], [networkTrap.Url + "issuer.der"]));
        using var issuerKey = RSA.Create(2048);
        var issuerRequest = new CertificateRequest("CN=Absent fixture issuer " + Guid.NewGuid().ToString("N"), issuerKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        issuerRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        issuerRequest.CertificateExtensions.Add(new X509KeyUsageExtension(System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.KeyCertSign, true));
        using var issuer = issuerRequest.CreateSelfSigned(now.Minus(Duration.FromMinutes(2)).ToDateTimeOffset(), now.Plus(Duration.FromDays(2)).ToDateTimeOffset());
        using var publicCertificate = request.Create(issuer, now.Minus(Duration.FromMinutes(1)).ToDateTimeOffset(), now.Plus(Duration.FromDays(1)).ToDateTimeOffset(), RandomNumberGenerator.GetBytes(16));
        using var certificate = publicCertificate.CopyWithPrivateKey(key);
        var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).ToCharArray();
        var bundle = certificate.Export(X509ContentType.Pkcs12, new string(password));
        var service = new WindowsSmimeService(accounts, new SystemAppClock());
        try
        {
            Assert.Empty(await service.ListAsync(account));
            await Assert.ThrowsAsync<ArgumentException>(() => service.ImportAsync(other, bundle, password));
            Assert.Empty(await service.ListAsync(account));
            await service.ImportAsync(account, bundle, password);
            Assert.Equal(certificate.Thumbprint, Assert.Single(await service.ListAsync(account)).Thumbprint);
            await service.ImportAsync(account, bundle, password); // Idempotent; no second private key.
            Assert.Single(await service.ListAsync(account));
            var drafts = services.GetRequiredService<DraftRepository>();
            var composer = new ComposeService(services.GetRequiredService<OutboxRepository>(), accounts, new SystemAppClock(), drafts, service);
            var draft = new ComposeDraft(account, "unfinished recipient", "", "", "private draft", "controlled draft body", Smime: new(false, true));
            var draftId = await composer.SaveDraftAsync(null, draft);
            Assert.True(await composer.IsDraftLocalOnlyAsync(draftId));
            Assert.Empty(await drafts.PendingAsync(account, CancellationToken.None));
            draft = draft with { Smime = new(false, true, certificate.Thumbprint) };
            await composer.SaveDraftAsync(draftId, draft);
            Assert.False(await composer.IsDraftLocalOnlyAsync(draftId));
            var queuedDraft = Assert.Single(await drafts.PendingAsync(account, CancellationToken.None));
            await using (var server = new LoopbackMailServerTests.Server(true, "drafts"))
            await using (var provider = server.Provider())
            {
                await provider.SaveDraftAsync(null, queuedDraft.RawMime);
                Assert.DoesNotContain("controlled draft body", server.Data, StringComparison.Ordinal);
                using var received = await MimeMessage.LoadAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(server.Data)));
                Assert.IsType<ApplicationPkcs7Mime>(received.Body);
                Assert.Equal(SmimeState.DecryptedUnsigned, WindowsSmimeService.Inspect(received, CancellationToken.None, out var receivedEncrypted));
                Assert.True(receivedEncrypted); Assert.Contains("controlled draft body", received.TextBody);
            }
            using (var draftMessage = await MimeMessage.LoadAsync(new MemoryStream(queuedDraft.RawMime)))
            {
                Assert.IsType<ApplicationPkcs7Mime>(draftMessage.Body);
                Assert.Equal(SmimeState.DecryptedUnsigned, WindowsSmimeService.Inspect(draftMessage, CancellationToken.None, out var wasEncrypted));
                Assert.True(wasEncrypted);
                Assert.Contains("controlled draft body", draftMessage.TextBody);
            }
            await composer.SaveDraftAsync(draftId, draft);
            var unchanged = Assert.Single(await drafts.PendingAsync(account, CancellationToken.None));
            Assert.Equal(queuedDraft.Revision, unchanged.Revision);
            Assert.Equal(queuedDraft.RawMime, unchanged.RawMime);
            await drafts.MarkSyncedAsync(queuedDraft, "fixture-server-id", CancellationToken.None);
            await composer.SaveDraftAsync(draftId, draft);
            Assert.Empty(await drafts.PendingAsync(account, CancellationToken.None));
            var firstStage = await drafts.StageProtectedAsync(draftId, draft with { Body = "first edit" }, [1]);
            var newerStage = await drafts.StageProtectedAsync(draftId, draft with { Body = "newer edit" }, [2]);
            await drafts.CompleteProtectionAsync(draftId, account, firstStage.Revision, [3]);
            await drafts.CompleteProtectionAsync(draftId, other, newerStage.Revision, [4]);
            Assert.True(await drafts.IsLocalOnlyAsync(draftId));
            Assert.Empty(await drafts.PendingAsync(account, CancellationToken.None));
            await composer.SaveDraftAsync(draftId, draft with { Body = "newer edit" });
            Assert.False(await drafts.IsLocalOnlyAsync(draftId));
            await drafts.DiscardAsync(draftId);
            await Assert.ThrowsAsync<InvalidOperationException>(() => composer.SaveDraftAsync(draftId, draft with { Body = "late autosave" }));
            Assert.Equal("deleting", Assert.Single(await drafts.PendingAsync(account, CancellationToken.None)).State);
            using var original = new MimeMessage(); original.From.Add(MailboxAddress.Parse(address)); original.To.Add(MailboxAddress.Parse(address));
            original.Body = new TextPart("plain") { Text = "controlled protected content" };
            using var input = new MemoryStream(); await original.WriteToAsync(input);
            var protectedBytes = await service.ProtectAsync(account, input.ToArray(), new(true, true, certificate.Thumbprint));
            using var protectedMessage = await MimeMessage.LoadAsync(new MemoryStream(protectedBytes));
            Assert.IsType<ApplicationPkcs7Mime>(protectedMessage.Body);
            Assert.Equal(SmimeState.Untrusted, WindowsSmimeService.Inspect(protectedMessage, CancellationToken.None));
            Assert.Contains("controlled protected content", protectedMessage.TextBody);
            var signedBytes = await service.ProtectAsync(account, input.ToArray(), new(true, false, certificate.Thumbprint));
            using var mismatched = await MimeMessage.LoadAsync(new MemoryStream(signedBytes)); mismatched.From.Clear(); mismatched.From.Add(MailboxAddress.Parse("impostor@example.test"));
            Assert.Equal(SmimeState.IdentityMismatch, WindowsSmimeService.Inspect(mismatched, CancellationToken.None));
            using var tampered = await MimeMessage.LoadAsync(new MemoryStream(signedBytes)); ((TextPart)((MultipartSigned)tampered.Body!)[0]).Text = "tampered";
            Assert.Equal(SmimeState.Invalid, WindowsSmimeService.Inspect(tampered, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentException>(() => service.ProtectAsync(other, input.ToArray(), new(true, false, certificate.Thumbprint)));
            original.To.Add(MailboxAddress.Parse("missing@example.test")); input.SetLength(0); await original.WriteToAsync(input);
            await Assert.ThrowsAsync<ArgumentException>(() => service.ProtectAsync(account, input.ToArray(), new(false, true)));
            var encryptedOnly = await service.ProtectAsync(account, (await RawSelfAsync(address)), new(false, true));
            using var decryptedUnsigned = await MimeMessage.LoadAsync(new MemoryStream(encryptedOnly));
            Assert.Equal(SmimeState.DecryptedUnsigned, WindowsSmimeService.Inspect(decryptedUnsigned, CancellationToken.None));
            using var absentKey = RSA.Create(2048);
            var absentRequest = new CertificateRequest("CN=Unavailable fixture,E=absent@example.test", absentKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var absent = absentRequest.CreateSelfSigned(now.Minus(Duration.FromMinutes(1)).ToDateTimeOffset(), now.Plus(Duration.FromDays(1)).ToDateTimeOffset());
            using var native = new WindowsSecureMimeContext(StoreLocation.CurrentUser);
            using var unavailable = new MimeMessage(); unavailable.Body = ApplicationPkcs7Mime.Encrypt(native, new CmsRecipientCollection { new(absent) }, new TextPart("plain") { Text = "absent key" });
            Assert.Equal(SmimeState.CannotDecrypt, WindowsSmimeService.Inspect(unavailable, CancellationToken.None));
            Assert.Equal(0, networkTrap.Requests);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bundle); Array.Clear(password);
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser); store.Open(OpenFlags.ReadWrite);
            foreach (var imported in store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, false))
                using (imported)
                using (var persisted = imported.GetRSAPrivateKey())
                {
                    store.Remove(imported);
                    if (persisted is RSACng cng) cng.Key.Delete();
                    else if (persisted is RSACryptoServiceProvider csp) csp.PersistKeyInCsp = false;
                }
            using var addressBook = new X509Store(StoreName.AddressBook, StoreLocation.CurrentUser); addressBook.Open(OpenFlags.ReadWrite);
            foreach (var imported in addressBook.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, false)) using (imported) addressBook.Remove(imported);
            await services.DisposeAsync(); SqliteConnection.ClearAllPools(); Directory.Delete(directory, true);
        }
    }
    private static async Task<byte[]> RawSelfAsync(string address)
    {
        using var message = new MimeMessage(); message.From.Add(MailboxAddress.Parse(address)); message.To.Add(MailboxAddress.Parse(address)); message.Body = new TextPart("plain") { Text = "self fixture" };
        using var output = new MemoryStream(); await message.WriteToAsync(output); return output.ToArray();
    }
    private sealed class CertificateNetworkTrap : IAsyncDisposable
    {
        private readonly System.Net.Sockets.TcpListener listener = new(System.Net.IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stop = new();
        private readonly Task running;
        private int requests;
        public int Requests => Volatile.Read(ref requests);
        public string Url { get; }
        public CertificateNetworkTrap()
        {
            listener.Start(); Url = "http://127.0.0.1:" + ((System.Net.IPEndPoint)listener.LocalEndpoint).Port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/";
            running = Task.Run(async () =>
            {
                try
                {
                    while (!stop.IsCancellationRequested)
                    {
                        using var client = await listener.AcceptTcpClientAsync(stop.Token); Interlocked.Increment(ref requests);
                        await client.GetStream().WriteAsync("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), stop.Token);
                    }
                }
                catch (Exception error) when (error is OperationCanceledException or System.Net.Sockets.SocketException or IOException) { }
            });
        }
        public async ValueTask DisposeAsync() { await stop.CancelAsync(); listener.Stop(); await running; stop.Dispose(); }
    }

}
