using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using App.Core.Accounts;
using App.Data;
using App.Data.Repositories;
using App.Data.Sqlite;
using App.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using App.Core.Providers;
using App.Mail.Imap;
using MimeKit;

namespace App.IntegrationTests;

/// <summary>Actual TLS sockets and MailKit clients. The certificate is pinned per fixture, never trusted by the OS.</summary>
public sealed class LoopbackMailServerTests
{
    [Fact]
    public async Task InboxRootIsIncludedWhenPersonalNamespaceListsOnlyItsChildren()
    {
        await using var server = new Server(true, "inbox-namespace"); await using var provider = server.Provider();
        var folders = await provider.ListFoldersAsync();
        var inbox = Assert.Single(folders.Where(f => f.Role == "inbox"));
        Assert.Equal("INBOX", inbox.Id); Assert.True(inbox.IsSelectable);
        Assert.Contains(folders, f => f.Id == "INBOX.Sent" && f.Role == "sent");
    }

    [Fact]
    public async Task IdleWakeupQueuesNormalAccountSyncAndStopsItsConnection()
    {
        var directory = Path.Combine(Path.GetTempPath(), "waraka-idle-" + Guid.NewGuid().ToString("N"));
        var registrations = new ServiceCollection();
        registrations.AddMailtreeData(Path.Combine(directory, "mail.db"));
        await using var services = registrations.BuildServiceProvider();
        try
        {
            var database = services.GetRequiredService<SqliteDatabase>(); await database.InitializeAsync();
            var accounts = services.GetRequiredService<AccountRepository>();
            var config = AccountConfigSerializer.SerializeImapConfig(new("fixture.example.test", UserName: "fixture@example.test"));
            var account = await accounts.AddAsync("Fixture", "imap", "fixture@example.test", config, "fixture-reference", "{}");
            await using var server = new Server(true, "idle");
            var queue = new PushQueue(); var factory = new PushFactory(server);
            using var scheduler = new ImapPushScheduler(accounts, factory, queue);
            try
            {
                await scheduler.StartAsync(CancellationToken.None);
                var job = await queue.Received.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(account, job.AccountId); Assert.Equal(SyncJobKind.Account, job.Kind); Assert.Equal(1, factory.Created);
            }
            finally { await scheduler.StopAsync(CancellationToken.None); }
            Assert.Contains("DONE", server.Commands);
            Assert.Contains(server.Commands, command => command.EndsWith(" LOGOUT", StringComparison.Ordinal));
        }
        finally { await services.DisposeAsync(); SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }
    private sealed class PushFactory(Server server) : IMailProviderFactory
    {
        public int Created;
        public Task<IMailProvider> CreateForAccountAsync(long accountId, CancellationToken cancellationToken = default) { Interlocked.Increment(ref Created); return Task.FromResult<IMailProvider>(server.Provider()); }
        public Task<IMailProvider> GetDefaultProviderAsync(CancellationToken cancellationToken = default) => CreateForAccountAsync(0, cancellationToken);
    }
    private sealed class PushQueue : IJobQueue
    {
        public TaskCompletionSource<SyncJob> Received { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task EnqueueAsync(SyncJob job, CancellationToken cancellationToken = default) { Received.TrySetResult(job); return Task.CompletedTask; }
    }
    [Fact]
    public async Task InboxIdleReceivesChangesAndEndsBeforeFurtherCommands()
    {
        await using var server = new Server(true, "idle"); await using var provider = server.Provider();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Assert.True(await provider.WaitForInboxChangeAsync(timeout.Token));
        Assert.Contains("DONE", server.Commands);
        Assert.Empty(await provider.FetchHeadersAsync("INBOX", 50, cancellationToken: timeout.Token));
    }
    [Fact]
    public async Task InboxIdleCancellationSendsDoneAndUnsupportedServersKeepPolling()
    {
        await using (var server = new Server(true, "idle-wait"))
        await using (var provider = server.Provider())
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.WaitForInboxChangeAsync(stop.Token));
            Assert.Contains("DONE", server.Commands);
        }
        await using var unsupported = new Server(true); await using var fallback = unsupported.Provider();
        Assert.False(await fallback.WaitForInboxChangeAsync());
        Assert.DoesNotContain(unsupported.Commands, command => command.EndsWith(" IDLE", StringComparison.Ordinal));
        Assert.Empty(await fallback.FetchHeadersAsync("INBOX", 50));
    }
    [Fact]
    public async Task DraftAppendRetryReusesRevisionAndDoesNotExpungeUnrelatedMail()
    {
        await using var server = new Server(true, "drafts"); await using var provider = server.Provider();
        var first = await provider.SaveDraftAsync(null, Message());
        Assert.Equal(ImapMessageIdentity.Create("Drafts", 123, 8), first);
        Assert.Equal(first, await provider.SaveDraftAsync(first, Message()));
        Assert.Single(server.Commands.Where(c => c.Contains(" APPEND ", StringComparison.Ordinal)));
        Assert.DoesNotContain(server.Commands, c => c.Contains("EXPUNGE", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("controlled body", server.Data);
    }

    [Fact]
    public async Task SmtpUsesEnvelopeBccAndNeverTransmitsBccHeader()
    {
        await using var server = new Server(false);
        await using var provider = server.Provider();
        await provider.SendAsync(Message());
        Assert.Contains(server.Commands, c => c.Contains("hidden@example.test", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Bcc:", server.Data, StringComparison.OrdinalIgnoreCase);
        using var received = MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(server.Data)));
        Assert.Equal("controlled body", received.TextBody?.Trim());
    }
    [Theory]
    [InlineData("reject", ProviderErrorKind.Server)]
    [InlineData("disconnect", ProviderErrorKind.DeliveryUncertain)]
    public async Task SmtpRejectAndAmbiguousDisconnectAreClassifiedDifferently(string mode, ProviderErrorKind expected)
    {
        await using var server = new Server(false, mode); await using var provider = server.Provider();
        var error = await Assert.ThrowsAsync<ProviderException>(() => provider.SendAsync(Message())); Assert.Equal(expected, error.Kind);
    }
    [Fact]
    public async Task ImapListsHierarchyAndHandlesEmptyFolderAndOpaqueSnapshot()
    {
        await using var server = new Server(true); await using var provider = server.Provider();
        Assert.Contains(await provider.ListFoldersAsync(), f => f.Id == "Projects/Nested");
        Assert.Empty(await provider.FetchHeadersAsync("Projects/Nested", 50));
        Assert.Empty((await provider.GetFolderSnapshotAsync("INBOX"))!.MessageIds);
    }
    [Fact]
    public async Task ChangedUidValidityPreventsFetchingOrMutatingOldMessage()
    {
        await using var server = new Server(true); await using var provider = server.Provider();
        var old = ImapMessageIdentity.Create("INBOX", 999, 7);
        var error = await Assert.ThrowsAsync<ProviderException>(() => provider.FetchContentAsync(old)); Assert.Equal(ProviderErrorKind.Conflict, error.Kind);
        Assert.DoesNotContain(server.Commands, c => c.Contains("FETCH", StringComparison.OrdinalIgnoreCase));
    }
    [Fact]
    public async Task ImapAuthenticationFailureDoesNotExposeSecret()
    {
        await using var server = new Server(true, "reject"); await using var provider = server.Provider();
        var error = await Assert.ThrowsAsync<ProviderException>(() => provider.TestConnectionAsync()); Assert.Equal(ProviderErrorKind.Authentication, error.Kind);
        Assert.DoesNotContain("test-password", error.Message);
    }
    private static byte[] Message()
    {
        using var message = new MimeMessage(); message.From.Add(MailboxAddress.Parse("sender@example.test")); message.To.Add(MailboxAddress.Parse("visible@example.test")); message.Bcc.Add(MailboxAddress.Parse("hidden@example.test"));
        message.MessageId = "controlled-draft@example.test"; message.Subject = "controlled fixture"; message.Body = new TextPart("plain") { Text = "controlled body" };
        var options = FormatOptions.Default.Clone(); options.HiddenHeaders.Remove(HeaderId.Bcc); using var stream = new MemoryStream(); message.WriteTo(options, stream); return stream.ToArray();
    }
    [Fact]
    public async Task AttachmentDownloadDecodesOnlyTheRequestedMimePartOverTls()
    {
        await using var server = new Server(true, "attachment"); await using var provider = server.Provider(); using var target = new MemoryStream();
        await provider.DownloadAttachmentAsync(ImapMessageIdentity.Create("INBOX", 123, 7), "mime:2", target);
        Assert.Equal("controlled file", Encoding.UTF8.GetString(target.ToArray()));
        Assert.Contains(server.Commands, c => c.Contains("BODY.PEEK[2.MIME]", StringComparison.Ordinal));
        Assert.DoesNotContain(server.Commands, c => c.Contains("BODY.PEEK[]", StringComparison.Ordinal));
    }
    private sealed class Server : IAsyncDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource lifetime = new(TimeSpan.FromSeconds(15));
        private readonly X509Certificate2 certificate;
        private readonly Task run; private readonly bool imap; private readonly string mode;
        public List<string> Commands { get; } = []; public string Data { get; private set; } = "";
        public Server(bool imap, string mode = "normal")
        {
            this.imap = imap; this.mode = mode;
            using var rsa = RSA.Create(2048); var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(15));
            certificate = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.DefaultKeySet);
            listener.Start(); run = RunAsync();
        }
        public MailKitImapProvider Provider() => new(new("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, true, "sender@example.test", "password", "127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, true), _ => Task.FromResult("test-password"))
        { TestCertificateValidation = (_, cert, _, _) => cert is not null && cert.GetCertHashString(HashAlgorithmName.SHA256) == certificate.GetCertHashString(HashAlgorithmName.SHA256) };
        private async Task RunAsync()
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync(lifetime.Token); await using var stream = new SslStream(client.GetStream(), false);
                await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, lifetime.Token);
                using var reader = new StreamReader(stream, Encoding.UTF8); await using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
                if (imap) await ImapAsync(reader, writer); else await SmtpAsync(reader, writer);
            }
            catch (Exception e) when (e is OperationCanceledException or IOException or SocketException or ObjectDisposedException) { }
        }
        private async Task SmtpAsync(StreamReader reader, StreamWriter writer)
        {
            await writer.WriteLineAsync("220 localhost controlled SMTP");
            while (await reader.ReadLineAsync(lifetime.Token) is { } line)
            {
                Commands.Add(line);
                if (line.StartsWith("EHLO")) await writer.WriteLineAsync("250-localhost\r\n250-AUTH PLAIN\r\n250 SIZE 10485760");
                else if (line.StartsWith("AUTH")) { if (line.Split(' ').Length < 3) { await writer.WriteLineAsync("334 "); _ = await reader.ReadLineAsync(lifetime.Token); } await writer.WriteLineAsync("235 2.7.0 Accepted"); }
                else if (line == "DATA")
                {
                    if (mode == "reject") { await writer.WriteLineAsync("550 5.7.1 Controlled rejection"); continue; }
                    await writer.WriteLineAsync("354 End with dot"); var body = new StringBuilder();
                    while (await reader.ReadLineAsync(lifetime.Token) is { } data && data != ".") body.AppendLine(data.StartsWith("..") ? data[1..] : data);
                    Data = body.ToString(); if (mode == "disconnect") return; await writer.WriteLineAsync("250 2.0.0 Accepted");
                }
                else if (line == "QUIT") { await writer.WriteLineAsync("221 Bye"); return; }
                else await writer.WriteLineAsync("250 OK");
            }
        }
        private async Task ImapAsync(StreamReader reader, StreamWriter writer)
        {
            var caps = "IMAP4rev1 NAMESPACE UIDPLUS SPECIAL-USE AUTH=PLAIN" + (mode.StartsWith("idle", StringComparison.Ordinal) ? " IDLE" : "");
            var draftAppended = false;
            await writer.WriteLineAsync("* OK [CAPABILITY " + caps + "] Controlled IMAP");
            while (await reader.ReadLineAsync(lifetime.Token) is { } line)
            {
                Commands.Add(line); var split = line.IndexOf(' '); var tag = line[..split]; var command = line[(split + 1)..];
                if (command.StartsWith("CAPABILITY")) await writer.WriteLineAsync("* CAPABILITY " + caps);
                else if (command.StartsWith("AUTHENTICATE") || command.StartsWith("LOGIN"))
                {
                    if (command.StartsWith("AUTHENTICATE") && command.Split(' ').Length < 3) { await writer.WriteLineAsync("+ "); _ = await reader.ReadLineAsync(lifetime.Token); }
                    await writer.WriteLineAsync(tag + (mode == "reject" ? " NO [AUTHENTICATIONFAILED] Controlled failure" : " OK [CAPABILITY " + caps + "] Authenticated")); continue;
                }
                else if (command == "IDLE")
                {
                    await writer.WriteLineAsync("+ Idling");
                    if (mode == "idle") await writer.WriteLineAsync("* 1 EXISTS");
                    Assert.Equal("DONE", await reader.ReadLineAsync(lifetime.Token)); Commands.Add("DONE");
                    await writer.WriteLineAsync(tag + " OK Idle completed"); continue;
                }
                else if (command.StartsWith("NAMESPACE")) await writer.WriteLineAsync(mode == "inbox-namespace" ? "* NAMESPACE ((\"INBOX.\" \".\")) NIL NIL" : "* NAMESPACE ((\"\" \"/\")) NIL NIL");
                else if (command.StartsWith("LIST")) await writer.WriteLineAsync(mode == "inbox-namespace" ? "* LIST (\\HasNoChildren \\Sent) \".\" \"INBOX.Sent\"" : "* LIST (\\HasNoChildren) \"/\" \"INBOX\"\r\n* LIST (\\HasNoChildren) \"/\" \"Projects/Nested\"" + (mode == "drafts" ? "\r\n* LIST (\\HasNoChildren \\Drafts) \"/\" \"Drafts\"" : ""));
                else if (command.StartsWith("APPEND", StringComparison.Ordinal) && mode == "drafts")
                {
                    var literal = int.Parse(command[(command.LastIndexOf('{') + 1)..].TrimEnd('}'), System.Globalization.CultureInfo.InvariantCulture);
                    Assert.InRange(literal, 1, 65536);
                    await writer.WriteLineAsync("+ Continue");
                    var buffer = new char[literal]; var offset = 0;
                    while (offset < literal) { var read = await reader.ReadAsync(buffer.AsMemory(offset), lifetime.Token); if (read == 0) throw new EndOfStreamException(); offset += read; }
                    Data = new string(buffer); _ = await reader.ReadLineAsync(lifetime.Token); draftAppended = true;
                    await writer.WriteLineAsync(tag + " OK [APPENDUID 123 8] Saved"); continue;
                }
                else if (command.StartsWith("SELECT") || command.StartsWith("EXAMINE"))
                {
                    await writer.WriteLineAsync((mode == "attachment" ? "* 1 EXISTS" : "* 0 EXISTS") + "\r\n* 0 RECENT\r\n* FLAGS (\\Seen \\Deleted \\Draft \\Flagged)\r\n* OK [UIDVALIDITY 123] Stable\r\n* OK [UIDNEXT 8] Next");
                    await writer.WriteLineAsync(tag + (command.StartsWith("EXAMINE") ? " OK [READ-ONLY] Open" : " OK [READ-WRITE] Open")); continue;
                }
                else if (command.StartsWith("UID SEARCH") || command.StartsWith("SEARCH")) await writer.WriteLineAsync(mode == "drafts" && draftAppended ? "* SEARCH 8" : "* SEARCH");
                else if (command.StartsWith("UID FETCH") && mode == "attachment")
                {
                    var section = command.Contains("2.MIME", StringComparison.Ordinal) ? "2.MIME" : "2";
                    var content = section == "2.MIME" ? "Content-Type: text/plain\r\nContent-Transfer-Encoding: base64\r\nContent-Disposition: attachment; filename=report.txt\r\n\r\n" : Convert.ToBase64String(Encoding.UTF8.GetBytes("controlled file"));
                    await writer.WriteLineAsync($"* 1 FETCH (UID 7 BODY[{section}]<0> {{{Encoding.UTF8.GetByteCount(content)}}}\r\n{content})");
                }
                else if (command.StartsWith("LOGOUT")) { await writer.WriteLineAsync("* BYE Done\r\n" + tag + " OK Logout"); return; }
                await writer.WriteLineAsync(tag + " OK Completed");
            }
        }
        public async ValueTask DisposeAsync() { lifetime.Cancel(); listener.Stop(); await run; certificate.Dispose(); lifetime.Dispose(); }
    }
}
