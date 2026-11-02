using App.Core.Calendar;
using App.Core.Contacts;
using App.Core.Time;
using App.Data.Migrations;
using App.Data.Repositories;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;

namespace App.Data.Tests;

public sealed class LocalWorkspaceTests : IAsyncLifetime
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "waraka-local-" + Guid.NewGuid().ToString("N") + ".db");
    private SqliteConnectionFactory connections = null!; private SqliteWriteQueue writes = null!;
    public async Task InitializeAsync()
    {
        connections = new(path); writes = new(connections);
        await new SqliteDatabase(connections, new SchemaMigrationRunner(new SystemAppClock(), [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration()])).InitializeAsync();
        await using (var c = await connections.OpenAsync()) { await using var cmd = c.CreateCommand(); cmd.CommandText = "INSERT INTO contacts(id,display_name) VALUES(90,'Historical unowned');"; await cmd.ExecuteNonQueryAsync(); }
        await new SqliteDatabase(connections, new SchemaMigrationRunner(new SystemAppClock(), [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration(), new ContactActivityMigration(), new CalendarRemindersMigration(), new LibraryExtractionMigration()])).InitializeAsync();
    }
    [Fact]
    public async Task PersonalContactsSurviveReopenWithoutAdoptingHistoricalOwnership()
    {
        var store = new LocalContactStore(connections, writes); Assert.Empty(await store.ListAsync()); Assert.Null(await store.FindAsync(90));
        var id = await store.SaveAsync(new(0, "Jane", ["jane@example.test", "JANE@example.test"], ["+1 555 0100"], "private notes"));
        var reopened = new LocalContactStore(new(path), writes); var contact = Assert.Single(await reopened.ListAsync("jane@example"));
        Assert.Single(await reopened.ListAsync("0100")); Assert.Equal(id, contact.Id); Assert.Single(contact.Emails); Assert.Equal("private notes", contact.Notes);
        await reopened.SaveAsync(contact with { DisplayName = "Updated", Emails = ["new@example.test"], Notes = "changed" });
        Assert.Empty(await reopened.ListAsync("jane@example")); Assert.Equal("Updated", Assert.Single(await reopened.ListAsync()).DisplayName);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(new(90, "Do not overwrite", [], [], "")));
        await store.DeleteAsync(90); await store.DeleteAsync(id); Assert.Empty(await store.ListAsync());
        await using var connection = await connections.OpenAsync(); await using var query = connection.CreateCommand(); query.CommandText = "SELECT display_name FROM contacts WHERE id=90"; Assert.Equal("Historical unowned", await query.ExecuteScalarAsync());
    }
    [Fact]
    public async Task LocalCalendarEventsRoundTripAndCannotCrossCalendarBoundaries()
    {
        var store = new LocalCalendarStore(connections, writes); var first = await store.CreateCalendarAsync("Personal"); var other = await store.CreateCalendarAsync("Other");
        var document = new CalendarDocument("uid", "BEGIN:VCALENDAR\r\nEND:VCALENDAR", "Appointment", "Here", "Africa/Nairobi", false);
        var id = await store.SaveEventAsync(first, null, document); var saved = Assert.Single(await new LocalCalendarStore(new(path), writes).ListEventsAsync(first)); Assert.Equal(document, saved.Document);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveEventAsync(other, id, document with { Summary = "wrong" }));
        await store.DeleteEventAsync(other, id); Assert.Single(await store.ListEventsAsync(first));
        await store.SaveEventAsync(first, id, document with { Summary = "Changed" }); Assert.Equal("Changed", Assert.Single(await store.ListEventsAsync(first)).Document.Summary);
        await store.DeleteEventAsync(first, id); Assert.Empty(await store.ListEventsAsync(first)); Assert.Equal(2, (await store.ListCalendarsAsync()).Count);
    }
    [Fact]
    public async Task PersonalSuggestionsExcludeHistoricalUnownedContactsAndSurviveWithoutOwningMailAccount()
    {
        var store = new LocalContactStore(connections, writes); await store.SaveAsync(new(0, "Personal", ["person@example.test"], [], ""));
        var suggestions = new App.Data.RecipientSuggestions(connections); Assert.Single(await suggestions.FindAsync(999, "person")); Assert.Empty(await suggestions.FindAsync(999, "historical"));
        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveAsync(new(0, "Bad", ["not-an-address"], [], "")));
    }
    [Fact]
    public async Task ContactImportIsAtomicAndIdempotentAndDoesNotOverwriteUserEdits()
    {
        var store = new LocalContactStore(connections, writes);
        var original = new LocalContact(0, "Imported", ["import@example.test"], [], "source", "urn:test:import", "BEGIN:VCARD\r\nEND:VCARD");
        Assert.Equal(new App.Core.Contacts.ContactImportResult(1, 0), await store.ImportAsync([original]));
        var saved = Assert.Single(await store.ListAsync()); await store.SaveAsync(saved with { DisplayName = "User correction" });
        Assert.Equal(new App.Core.Contacts.ContactImportResult(0, 1), await store.ImportAsync([original]));
        var reopened = Assert.Single(await new LocalContactStore(new(path), writes).ListAsync()); Assert.Equal("User correction", reopened.DisplayName); Assert.Equal(original.Uid, reopened.Uid); Assert.Equal(original.RawVCard, reopened.RawVCard);
        await Assert.ThrowsAsync<ArgumentException>(() => store.ImportAsync([original with { Uid = "urn:new" }, original with { DisplayName = "", Uid = "urn:invalid" }])); Assert.Single(await store.ListAsync());
    }
    [Fact]
    public async Task DatabaseFailureMidImportRollsBackEarlierContactsAndChildren()
    {
        await using (var connection = await connections.OpenAsync())
        {
            await using var command = connection.CreateCommand(); command.CommandText = "CREATE TRIGGER reject_import_fixture BEFORE INSERT ON contacts WHEN NEW.uid='urn:test:reject' BEGIN SELECT RAISE(ABORT,'synthetic import rejection'); END"; await command.ExecuteNonQueryAsync();
        }
        var store = new LocalContactStore(connections, writes);
        await Assert.ThrowsAsync<SqliteException>(() => store.ImportAsync([
            new(0,"First",["first@example.test"],[],"","urn:test:first"),
            new(0,"Rejected",["second@example.test"],[],"","urn:test:reject")]));
        Assert.Empty(await store.ListAsync());
        await using var read = await connections.OpenAsync(); await using var query = read.CreateCommand(); query.CommandText = "SELECT count(*) FROM contact_emails"; Assert.Equal(0L, await query.ExecuteScalarAsync());
        query.CommandText = "SELECT count(*) FROM contacts WHERE id=90"; Assert.Equal(1L, await query.ExecuteScalarAsync());
    }
    [Fact]
    public async Task CalendarImportIsAtomicRepeatSafeAndDoesNotOverwriteExistingEvents()
    {
        var store = new LocalCalendarStore(connections, writes); var calendar = await store.CreateCalendarAsync("Personal"); var one = new CalendarDocument("one", "raw-one", "Original", null, "UTC", false); var two = one with { Uid = "two", Raw = "raw-two" };
        Assert.Equal(new CalendarImportResult(2, 0), await store.ImportAsync(calendar, [one, two])); Assert.Equal(new CalendarImportResult(0, 1), await store.ImportAsync(calendar, [one with { Summary = "Do not overwrite" }])); Assert.Equal("Original", (await store.ListEventsAsync(calendar)).First().Document.Summary);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ImportAsync(999, [one]));
        await using (var c = await connections.OpenAsync()) { await using var cmd = c.CreateCommand(); cmd.CommandText = "CREATE TRIGGER reject_calendar_fixture BEFORE INSERT ON events WHEN NEW.uid='reject' BEGIN SELECT RAISE(ABORT,'fixture'); END"; await cmd.ExecuteNonQueryAsync(); }
        await Assert.ThrowsAsync<SqliteException>(() => store.ImportAsync(calendar, [one with { Uid = "new" }, one with { Uid = "reject" }])); Assert.Equal(2, (await store.ListEventsAsync(calendar)).Count);
    }
    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools(); foreach (var suffix in new[] { "", "-wal", "-shm" }) if (File.Exists(path + suffix)) File.Delete(path + suffix); return Task.CompletedTask;
    }
}
