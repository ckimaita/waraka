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
    [Theory]
    [InlineData("capture-personal", true)]
    [InlineData("capture-bulk", false)]
    [InlineData("capture-unknown", false)]
    public async Task ClassificationFetchUsesSelectedHeadersAndUnknownIsNotPersonalMail(string mode, bool eligible)
    {
        await using var server = new Server(true, mode); await using var provider = server.Provider(); var headers = await provider.FetchHeadersAsync("INBOX", 100); var header = Assert.Single(headers);
        if (mode == "capture-unknown") Assert.Null(header.CaptureFacts); else { Assert.True(header.CaptureFacts!.Known); Assert.Equal(eligible, header.CaptureFacts.Eligible); }
        Assert.Contains(server.Commands, c => c.Contains("HEADER.FIELDS", StringComparison.Ordinal) && c.Contains("AUTO-SUBMITTED", StringComparison.OrdinalIgnoreCase) && c.Contains("LIST-ID", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(server.Commands, c => c.Contains("BODY.PEEK[]", StringComparison.Ordinal));
    }
    [Fact]
    public async Task QresyncVanishedDuringIdleWakesNormalSyncAndCompletesDone()
    {
        await using var server = new Server(true, "qresync"); await using var provider = server.Provider();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Assert.True(await provider.WaitForInboxChangeAsync(deadline.Token)); Assert.Contains("DONE", server.Commands);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DraftAndSmtpRoundTripsPreserveUnicodeAttachmentsAndReplyThreading(bool draft)
    {
        await using var server = new Server(draft, draft ? "drafts" : "normal"); await using var provider = server.Provider();
        using var message = new MimeMessage(); message.From.Add(MailboxAddress.Parse("sender@example.test"));
        message.To.Add(MailboxAddress.Parse("visible@example.test")); message.Cc.Add(MailboxAddress.Parse("copy@example.test")); message.Bcc.Add(MailboxAddress.Parse("hidden@example.test"));
        message.Subject = "Français العربية 日本語"; message.MessageId = "unicode-fixture@example.test";
        message.InReplyTo = "parent@example.test"; message.References.Add("root@example.test"); message.References.Add("parent@example.test");
        var builder = new BodyBuilder { TextBody = "Bonjour — مرحبا — こんにちは" }; builder.Attachments.Add("fixture.bin", new byte[] { 0, 1, 2, 255 }); message.Body = builder.ToMessageBody();
        message.Prepare(EncodingConstraint.SevenBit);
        var options = FormatOptions.Default.Clone(); options.HiddenHeaders.Remove(HeaderId.Bcc);
        using var stream = new MemoryStream(); await message.WriteToAsync(options, stream);
        if (draft) await provider.SaveDraftAsync(null, stream.ToArray()); else await provider.SendAsync(stream.ToArray());
        using var received = MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(server.Data)));
        Assert.Equal(message.Subject, received.Subject); Assert.Equal(builder.TextBody, received.TextBody);
        Assert.Equal(message.InReplyTo, received.InReplyTo); Assert.Equal(message.References, received.References);
        Assert.Single(received.To.Mailboxes); Assert.Single(received.Cc.Mailboxes);
        Assert.Equal(draft ? 1 : 0, received.Bcc.Mailboxes.Count());
        using var bytes = new MemoryStream(); await Assert.IsType<MimePart>(Assert.Single(received.Attachments)).Content!.DecodeToAsync(bytes);
        Assert.Equal(new byte[] { 0, 1, 2, 255 }, bytes.ToArray());
        Assert.DoesNotContain(server.Commands, command => command.Contains("EXPUNGE", StringComparison.OrdinalIgnoreCase));
    }
    [Theory]
    [InlineData("delta")]
    [InlineData("qresync")]
    public async Task IncrementalHeadersUseServerModSequencesAndRetainCheckpoint(string mode)
    {
        await using var server = new Server(true, mode); await using var provider = server.Provider();
        var delta = await provider.GetFolderChangesAsync("INBOX", new(123, 8, 100));
        Assert.NotNull(delta); Assert.Equal(200, delta.Snapshot.Checkpoint!.HighestModSequence);
        Assert.Contains(ImapMessageIdentity.Create("INBOX", 123, 7), delta.Snapshot.MessageIds);
        Assert.Contains("Seen", Assert.Single(delta.Headers).Flags);
        Assert.Contains(server.Commands, command => command.Contains("MODSEQ 100", StringComparison.Ordinal));
        if (mode == "qresync")
        {
            Assert.Contains(server.Commands, command => command.Contains("ENABLE QRESYNC", StringComparison.Ordinal));
            Assert.Contains(server.Commands, command => command.Contains("QRESYNC (123 100", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("delta-reset")]
    [InlineData("delta-rollback")]
    [InlineData("delta-nomodseq")]
    [InlineData("normal")]
    public async Task InvalidOrUnsupportedIncrementalStateFallsBackWithoutFetchingDeltas(string mode)
    {
        await using var server = new Server(true, mode); await using var provider = server.Provider();
        Assert.Null(await provider.GetFolderChangesAsync("INBOX", new(123, 8, 100)));
        Assert.DoesNotContain(server.Commands, command => command.Contains("UID FETCH", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LabelsAreRequestedOnlyWhenTheServerAdvertisesGmailMetadata()
    {
        await using var server = new Server(true, "labels"); await using var provider = server.Provider();
        var header = Assert.Single(await provider.FetchHeadersAsync("INBOX", 100));
        Assert.Equal(new[] { "Work", "\\Inbox" }, header.ProviderLabels);
        Assert.True(provider.Capabilities.Supports(ProviderCapability.Labels));
        Assert.Contains(server.Commands, command => command.Contains("X-GM-LABELS", StringComparison.Ordinal));
    }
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
    public async Task ServerDraftCanBeReopenedRevisedAndDeletedWithoutExpunge()
    {
        await using var server = new Server(true, "drafts"); await using var provider = server.Provider();
        var first = await provider.SaveDraftAsync(null, Message());
        Assert.Equal("controlled body", (await provider.FetchContentAsync(first)).Text!.TrimEnd('\r', '\n'));
        using var changed = MimeMessage.Load(new MemoryStream(Message())); changed.MessageId = "new-revision@example.test";
        changed.Body = new TextPart("plain") { Text = "edited server draft" };
        using var bytes = new MemoryStream(); await changed.WriteToAsync(bytes);
        var second = await provider.SaveDraftAsync(first, bytes.ToArray());
        Assert.NotEqual(first, second); Assert.Equal("edited server draft", (await provider.FetchContentAsync(second)).Text!.TrimEnd('\r', '\n'));
        await provider.SetFlagsAsync(second, new HashSet<string> { "Deleted", "Draft" });
        Assert.Empty((await provider.GetFolderSnapshotAsync("Drafts"))!.MessageIds);
        Assert.DoesNotContain(server.Commands, command => command.Contains("EXPUNGE", StringComparison.OrdinalIgnoreCase));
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
    internal sealed class Server : IAsyncDisposable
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
            if (mode.StartsWith("delta", StringComparison.Ordinal) || mode == "qresync") caps += " CONDSTORE";
            if (mode == "qresync") caps += " ENABLE QRESYNC IDLE";
            if (mode == "labels") caps += " X-GM-EXT-1";
            var draftMessages = new Dictionary<uint, string>(); var deletedDrafts = new HashSet<uint>();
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
                else if (command.StartsWith("ENABLE", StringComparison.Ordinal)) await writer.WriteLineAsync("* ENABLED QRESYNC");
                else if (command == "IDLE")
                {
                    await writer.WriteLineAsync("+ Idling");
                    if (mode == "idle") await writer.WriteLineAsync("* 1 EXISTS");
                    if (mode == "qresync") await writer.WriteLineAsync("* VANISHED 7");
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
                    Data = new string(buffer); _ = await reader.ReadLineAsync(lifetime.Token);
                    var uid = (uint)(8 + draftMessages.Count); draftMessages[uid] = Data;
                    await writer.WriteLineAsync("* " + draftMessages.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " EXISTS");
                    await writer.WriteLineAsync(tag + " OK [APPENDUID 123 " + uid.ToString(System.Globalization.CultureInfo.InvariantCulture) + "] Saved"); continue;
                }
                else if (command.StartsWith("SELECT") || command.StartsWith("EXAMINE"))
                {
                    var populated = mode.StartsWith("capture-", StringComparison.Ordinal) || mode == "attachment" || mode == "labels" || mode.StartsWith("delta", StringComparison.Ordinal) || mode == "qresync";
                    await writer.WriteLineAsync((populated ? "* 1 EXISTS" : "* 0 EXISTS") + "\r\n* 0 RECENT\r\n* FLAGS (\\Seen \\Deleted \\Draft \\Flagged)\r\n* OK [UIDVALIDITY " + (mode == "delta-reset" ? "456" : "123") + "] Stable\r\n* OK [UIDNEXT 8] Next");
                    if (mode.StartsWith("delta", StringComparison.Ordinal) || mode == "qresync") await writer.WriteLineAsync(mode == "delta-nomodseq" ? "* OK [NOMODSEQ] Unsupported" : "* OK [HIGHESTMODSEQ " + (mode == "delta-rollback" ? "50" : "200") + "] Sequence");
                    await writer.WriteLineAsync(tag + (command.StartsWith("EXAMINE") ? " OK [READ-ONLY] Open" : " OK [READ-WRITE] Open")); continue;
                }
                else if (command.StartsWith("UID SEARCH") || command.StartsWith("SEARCH"))
                {
                    var ids = new List<uint>();
                    if (mode == "drafts") foreach (var pair in draftMessages)
                        {
                            using var parsed = MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(pair.Value)));
                            if (command.Contains("HEADER", StringComparison.OrdinalIgnoreCase) ? command.Contains(parsed.MessageId!, StringComparison.Ordinal) : !deletedDrafts.Contains(pair.Key)) ids.Add(pair.Key);
                        }
                    await writer.WriteLineAsync(mode == "drafts" ? "* SEARCH" + (ids.Count == 0 ? "" : " " + string.Join(" ", ids)) : (mode.StartsWith("capture-", StringComparison.Ordinal) || mode is "delta" or "qresync" or "labels") ? "* SEARCH 7" : "* SEARCH");
                }
                else if (command.StartsWith("UID STORE", StringComparison.Ordinal) && mode == "drafts")
                {
                    if (command.Contains("\\Deleted", StringComparison.Ordinal)) deletedDrafts.Add(uint.Parse(command.Split(' ')[2], System.Globalization.CultureInfo.InvariantCulture));
                }
                else if (command.StartsWith("UID FETCH", StringComparison.Ordinal) && mode == "drafts")
                {
                    var uid = uint.Parse(command.Split(' ')[2], System.Globalization.CultureInfo.InvariantCulture);
                    if (draftMessages.TryGetValue(uid, out var raw))
                    {
                        if (command.Contains("BODYSTRUCTURE", StringComparison.Ordinal)) await writer.WriteLineAsync("* 1 FETCH (UID " + uid.ToString(System.Globalization.CultureInfo.InvariantCulture) + " BODYSTRUCTURE (\"TEXT\" \"PLAIN\" (\"CHARSET\" \"UTF-8\") NIL NIL \"7BIT\" 100 1))");
                        else await writer.WriteLineAsync("* 1 FETCH (UID " + uid.ToString(System.Globalization.CultureInfo.InvariantCulture) + " BODY[]<0> {" + Encoding.UTF8.GetByteCount(raw).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}\r\n" + raw + ")");
                    }
                }
                else if (command.StartsWith("UID FETCH", StringComparison.Ordinal) && mode.StartsWith("capture-", StringComparison.Ordinal))
                {
                    var captureHeaders = mode == "capture-bulk" ? "List-Id: newsletter.example.test\r\nPrecedence: bulk\r\n\r\n" : "\r\n";
                    var part = mode == "capture-unknown" ? "" : " BODY[HEADER.FIELDS (LIST-ID LIST-UNSUBSCRIBE PRECEDENCE AUTO-SUBMITTED)] {" + Encoding.UTF8.GetByteCount(captureHeaders).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}\r\n" + captureHeaders;
                    await writer.WriteLineAsync("* 1 FETCH (UID 7 FLAGS (\\Seen) INTERNALDATE \"31-Oct-2026 12:00:00 +0000\" RFC822.SIZE 100 ENVELOPE (NIL \"fixture\" ((NIL NIL \"sender\" \"example.test\")) NIL NIL ((NIL NIL \"to\" \"example.test\")) NIL NIL NIL \"<fixture@example.test>\")" + part + ")");
                }
                else if (command.StartsWith("UID FETCH", StringComparison.Ordinal) && mode is "delta" or "qresync" or "labels")
                {
                    await writer.WriteLineAsync("* 1 FETCH (UID 7 FLAGS (\\Seen) INTERNALDATE \"31-Oct-2026 12:00:00 +0000\" RFC822.SIZE 100 ENVELOPE (NIL \"fixture\" ((NIL NIL \"sender\" \"example.test\")) NIL NIL ((NIL NIL \"to\" \"example.test\")) NIL NIL NIL \"<fixture@example.test>\") BODYSTRUCTURE (\"TEXT\" \"PLAIN\" (\"CHARSET\" \"UTF-8\") NIL NIL \"7BIT\" 7 1)" + (mode == "labels" ? " X-GM-LABELS (\"Work\" \"\\\\Inbox\")" : " MODSEQ (200)") + ")");
                }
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
