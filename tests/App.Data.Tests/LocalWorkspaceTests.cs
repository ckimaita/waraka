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
        await new SqliteDatabase(connections, new SchemaMigrationRunner(new SystemAppClock(), [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration()])).InitializeAsync();
    }
    [Fact]
    public async Task PersonalContactsSurviveReopenWithoutAdoptingHistoricalOwnership()
    {
        var store = new LocalContactStore(connections, writes); Assert.Empty(await store.ListAsync());
        var id = await store.SaveAsync(new(0, "Jane", ["jane@example.test", "JANE@example.test"], ["+1 555 0100"], "private notes"));
        var reopened = new LocalContactStore(new(path), writes); var contact = Assert.Single(await reopened.ListAsync("jane@example"));
        Assert.Equal(id, contact.Id); Assert.Single(contact.Emails); Assert.Equal("private notes", contact.Notes);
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
    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools(); foreach (var suffix in new[] { "", "-wal", "-shm" }) if (File.Exists(path + suffix)) File.Delete(path + suffix); return Task.CompletedTask;
    }
}
