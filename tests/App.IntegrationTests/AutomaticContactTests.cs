using System.Text;
using App.Core.Contacts;
using App.Core.Time;
using App.Data;
using App.Data.Repositories;
using App.Data.Sqlite;
using App.Mail.Contacts;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using NodaTime;

namespace App.IntegrationTests;

public sealed class AutomaticContactTests : IAsyncLifetime
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "waraka-auto-contacts-" + Guid.NewGuid().ToString("N") + ".db");
    private readonly Clock clock = new(); private ServiceProvider services = null!; private long account, second, inbox; private int next;
    private T Get<T>() where T : notnull => services.GetRequiredService<T>();
    private AutomaticContactRepository Capture => Get<AutomaticContactRepository>();
    private ILocalContactStore People => Get<ILocalContactStore>();
    private Task Run(long? id = null) => new AutomaticContactWorker(Capture).ProcessAsync(id ?? account);
    public async Task InitializeAsync()
    {
        var collection = new ServiceCollection(); collection.AddMailtreeData(path); collection.AddSingleton<IAppClock>(clock); services = collection.BuildServiceProvider(); await Get<SqliteDatabase>().InitializeAsync();
        account = await Get<AccountRepository>().AddAsync("One", "imap", "me@example.test", "{}", "ref", "{}"); second = await Get<AccountRepository>().AddAsync("Two", "imap", "work@example.test", "{}", "ref2", "{}"); inbox = await Get<MailFolderRepository>().UpsertAsync(account, "INBOX", "inbox", null, null, null, null); await Capture.GetAsync();
    }
    private async Task<long> Incoming(string address, string? name = "Sender", ContactCaptureFacts? facts = null, long? folder = null, long? received = null)
        => await Get<MailReadRepository>().UpsertMessageAsync(folder ?? inbox, "message-" + (++next), "fixture", address, name, null, 12, 0, false, "none", null, receivedUtc: received ?? clock.Now.Plus(Duration.FromSeconds(next)).ToUnixTimeMilliseconds(), captureFacts: facts ?? new(true, true, false, false, false));
    [Fact]
    public async Task IncomingCaptureIsIdempotentAndNeverReplacesManualCorrections()
    {
        await Incoming("Friend@EXAMPLE.test", "Friend"); await Run(); var person = Assert.Single(await People.ListAsync()); Assert.Equal(ContactOrigins.AutomaticIncoming, person.Origins); Assert.False(person.Reviewed);
        await Run(); await Incoming("friend@example.test", "Different header name"); await Run(); Assert.Single(await People.ListAsync()); Assert.Equal("Friend", (await People.FindAsync(person.Id))!.DisplayName);
        await People.SaveAsync(person with { DisplayName = "My correction" }); await Incoming("friend@example.test", "Untrusted name"); await Run(); var edited = (await People.FindAsync(person.Id))!; Assert.Equal("My correction", edited.DisplayName); Assert.True(edited.Reviewed); Assert.Equal(ContactOrigins.AutomaticIncoming, edited.Origins);
        var manual = await People.SaveAsync(new(0, "Manual", ["manual@example.test"], [], "")); await Incoming("manual@example.test", "Other"); await Run(); Assert.Equal(ContactOrigins.Manual, (await People.FindAsync(manual))!.Origins); Assert.Equal("Manual", (await People.FindAsync(manual))!.DisplayName);
    }
    [Theory]
    [InlineData("noreply@example.test", false)]
    [InlineData("NO-REPLY+tag@example.test", false)]
    [InlineData("newsletters@example.test", false)]
    [InlineData("bounce@example.test", false)]
    [InlineData("me@example.test", false)]
    [InlineData("work@example.test", false)]
    [InlineData("support@example.test", true)]
    [InlineData("info@example.test", true)]
    [InlineData("alice@no-reply.example.test", true)]
    public async Task OnlyDocumentedGenericLocalPartsAndOwnIdentitiesAreExcluded(string address, bool expected)
    {
        await Incoming(address); await Run(); Assert.Equal(expected ? 1 : 0, (await People.ListAsync()).Count);
    }
    [Fact]
    public async Task BulkUnknownHistoricalAndExcludedFolderMailNeverCreateContacts()
    {
        await Incoming("bulk@example.test", facts: new(true, true, true, false, false)); await Incoming("robot@example.test", facts: new(true, true, false, false, true)); await Incoming("unknown@example.test", facts: new(false, true, false, false, false)); await Incoming("ambiguous@example.test", facts: new(true, false, false, false, false));
        await Incoming("old@example.test", received: clock.Now.Minus(Duration.FromDays(1)).ToUnixTimeMilliseconds());
        foreach (var role in new[] { "sent", "drafts", "junk", "trash" })
        {
            var folder = await Get<MailFolderRepository>().UpsertAsync(account, role, role, null, null, null, null); await Incoming(role + "@example.test", folder: folder);
        }
        await Run(); Assert.Empty(await People.ListAsync());
    }
    [Fact]
    public async Task RemovingAutoContactOrAddressPersistsSuppressionUntilExplicitReAdd()
    {
        await Incoming("friend@example.test"); await Run(); var person = Assert.Single(await People.ListAsync()); await People.DeleteAsync(person.Id); await Incoming("FRIEND@example.test"); await Run(); Assert.Empty(await People.ListAsync());
        var added = await People.SaveAsync(new(0, "Added by me", ["friend@example.test"], [], "")); await Incoming("friend@example.test", "Changed"); await Run(); Assert.Equal("Added by me", (await People.FindAsync(added))!.DisplayName);
        await People.SaveAsync((await People.FindAsync(added))! with { Emails = [] }); await Incoming("friend@example.test"); await Run(); Assert.Single(await People.ListAsync()); Assert.Empty((await People.FindAsync(added))!.Emails);
    }
    private async Task<long> Outgoing(string to = "Recipient <recipient@example.test>")
    {
        var raw = Encoding.UTF8.GetBytes("From: Me <me@example.test>\r\nTo: " + to + "\r\nCc: Second <second@example.test>\r\nBcc: hidden@example.test\r\nSubject: controlled\r\n\r\nbody"); return await Get<OutboxRepository>().EnqueueAsync(account, raw, null);
    }
    [Fact]
    public async Task OnlyAcknowledgedSubmissionsCaptureToCcNotBccOrFailedUncertainAndUndoneMail()
    {
        var outbox = Get<OutboxRepository>(); var pending = await Outgoing(); await Run(); Assert.Empty(await People.ListAsync()); await outbox.SetStateAsync(pending, "needs_review", "Uncertain"); await Run(); Assert.Empty(await People.ListAsync());
        var sentWithoutAck = await Outgoing(); await outbox.SetStateAsync(sentWithoutAck, "sent", null); await Run(); Assert.Empty(await People.ListAsync());
        var sent = await Outgoing(); await outbox.SetStateAsync(sent, "sent", null, submittedUtc: clock.Now.ToUnixTimeMilliseconds()); await Run(); var people = await People.ListAsync(); Assert.Equal(2, people.Count); Assert.DoesNotContain(people, p => p.Emails.Contains("hidden@example.test")); Assert.All(people, p => Assert.Equal(ContactOrigins.AutomaticOutgoing, p.Origins));
        await Run(); Assert.Equal(2, (await People.ListAsync()).Count);
    }
    [Fact]
    public async Task ParseFailureAfterSubmissionNeverRequeuesOrChangesTheSentMessage()
    {
        var id = await Get<OutboxRepository>().EnqueueAsync(account, Encoding.UTF8.GetBytes("not a mail header"), null); await Get<OutboxRepository>().SetStateAsync(id, "sent", null, submittedUtc: clock.Now.ToUnixTimeMilliseconds()); await Run(); Assert.Empty(await People.ListAsync());
        await using var c = await Get<SqliteConnectionFactory>().OpenAsync(); await using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT state FROM outbox WHERE id=$id"; cmd.Parameters.AddWithValue("$id", id); Assert.Equal("sent", await cmd.ExecuteScalarAsync());
    }
    [Fact]
    public async Task PauseReenableAndCustomRulesDoNotBackfillDisabledCorrespondence()
    {
        var settings = await Capture.GetAsync(); await Capture.SaveAsync(false, settings.ExcludedLocalParts); await Incoming("paused@example.test"); await Run(); Assert.Empty(await People.ListAsync()); clock.Now = clock.Now.Plus(Duration.FromDays(1)); await Capture.SaveAsync(true, settings.ExcludedLocalParts.Concat(["support"]).ToArray()); await Incoming("support@example.test"); await Incoming("friend@example.test"); await Run(); Assert.Equal("friend@example.test", Assert.Single(Assert.Single(await People.ListAsync()).Emails));
    }
    [Fact]
    public async Task AccountRemovalDropsOnlyUnreviewedAutoContactsWithoutAnotherSource()
    {
        await Incoming("single@example.test"); await Incoming("reviewed@example.test"); await Incoming("shared@example.test"); await Run(); var reviewed = (await People.ListAsync()).Single(p => p.Emails.Contains("reviewed@example.test")); await People.SaveAsync(reviewed with { Notes = "Keep" });
        var otherInbox = await Get<MailFolderRepository>().UpsertAsync(second, "INBOX", "inbox", null, null, null, null); await Incoming("shared@example.test", folder: otherInbox); await Run(second);
        await Get<AccountRepository>().DeleteAsync(account); var survivors = await People.ListAsync(); Assert.Equal(2, survivors.Count); Assert.DoesNotContain(survivors, p => p.Emails.Contains("single@example.test")); await Get<AccountRepository>().DeleteAsync(second); Assert.Single(await People.ListAsync()); Assert.Equal(reviewed.Id, Assert.Single(await People.ListAsync()).Id);
    }
    [Fact]
    public async Task ImportIsMarkedImportedRatherThanTrustingAnEmbeddedOriginClaim()
    {
        var codec = new VCardDocumentCodec(); var raw = "BEGIN:VCARD\r\nVERSION:4.0\r\nUID:urn:test:imported\r\nFN:Imported\r\nEMAIL:imported@example.test\r\nX-WARAKA-ORIGINS:SYNCED\r\nEND:VCARD\r\n"; await People.ImportAsync(codec.ReadMany(raw)); var person = Assert.Single(await People.ListAsync()); Assert.Equal(ContactOrigins.Imported, person.Origins); Assert.True(person.Reviewed); await Incoming("imported@example.test", "Changed"); await Run(); Assert.Equal("Imported", Assert.Single(await People.ListAsync()).DisplayName);
    }
    [Fact]
    public async Task UnknownFactsCanBeRetriedWhenHeaderEvidenceArrivesWithoutResurfacingDismissedContacts()
    {
        var id = await Incoming("delayed@example.test", facts: new(false, true, false, false, false)); await Run(); Assert.Empty(await People.ListAsync());
        await Get<MailReadRepository>().UpsertMessageAsync(inbox, "message-1", "fixture", "delayed@example.test", "Delayed", null, 12, 0, false, "none", null, receivedUtc: clock.Now.Plus(Duration.FromSeconds(1)).ToUnixTimeMilliseconds(), captureFacts: new(true, true, false, false, false)); await Run(); Assert.Equal("Delayed", Assert.Single(await People.ListAsync()).DisplayName);
    }
    [Theory]
    [InlineData("", true)]
    [InlineData("List-Id: list.example.test\r\n", false)]
    [InlineData("list-unsubscribe: <https://example.test/private>\r\n", false)]
    [InlineData("Precedence: BuLk\r\n", false)]
    [InlineData("Auto-Submitted: auto-replied\r\n", false)]
    [InlineData("Auto-Submitted: no; example=value\r\n", true)]
    public async Task ParsedHeaderClassifierDistinguishesKnownAbsenceFromAutomation(string raw, bool eligible)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(raw + "\r\n")); var headers = await HeaderList.LoadAsync(stream); Assert.Equal(eligible, ContactHeaderClassifier.Classify(headers, true)!.Eligible); Assert.Null(ContactHeaderClassifier.Classify(null, true));
    }
    public async Task DisposeAsync() { await services.DisposeAsync(); SqliteConnection.ClearAllPools(); foreach (var suffix in new[] { "", "-wal", "-shm" }) if (File.Exists(path + suffix)) File.Delete(path + suffix); }
    private sealed class Clock : IAppClock { public Instant Now = Instant.FromUtc(2026, 11, 1, 0, 0); public Instant GetCurrentInstant() => Now; }
}
