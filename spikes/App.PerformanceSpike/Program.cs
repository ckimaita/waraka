using System.Diagnostics;
using System.Text.Json;
using App.Core.Time;
using App.Data.Migrations;
using App.Data.Repositories;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;

var fixtureIndex = Array.IndexOf(args, "--fixture-directory");
var keepFixture = fixtureIndex >= 0;
var directory = keepFixture ? Path.GetFullPath(args[fixtureIndex + 1]) : Path.Combine(Path.GetTempPath(), "waraka-performance-" + Guid.NewGuid().ToString("N"));
if (keepFixture && Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any()) throw new InvalidOperationException("Fixture directory must be empty.");
Directory.CreateDirectory(directory);
var path = Path.Combine(directory, keepFixture ? "waraka.db" : "mail.db");
var factory = new SqliteConnectionFactory(path); var writes = new SqliteWriteQueue(factory);
var store = new SqliteDatabase(factory, new SchemaMigrationRunner(new SystemAppClock(), [new InitialSchemaMigration(), new MailIntegrityMigration(), new MailFeatureMigration(), new MessageReceivedMigration(), new ProviderLabelsMigration(), new LocalWorkspaceMigration(), new AutomaticContactsMigration(), new ContactActivityMigration(), new CalendarRemindersMigration(), new LibraryExtractionMigration()]));
try
{
    await store.InitializeAsync();
    var seed = Stopwatch.StartNew();
    await writes.ExecuteAsync(async (connection, transaction, token) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "INSERT INTO accounts(id,display_name,kind,email,config_json,secret_ref,sync_policy_json,created_utc) VALUES(1,'Benchmark','imap','synthetic@example.test','{}','unused','{}',0); INSERT INTO folders(id,account_id,server_path) VALUES(1,1,'INBOX');";
        await command.ExecuteNonQueryAsync(token);
        command.CommandText = "INSERT INTO messages(id,folder_id,server_id,subject,from_addr,date_utc,flags,body_state) VALUES($id,1,$server,$subject,'synthetic@example.test',$date,0,'cached'); INSERT INTO message_bodies(message_id,text_body) VALUES($id,'Synthetic cached body for production-schema testing');";
        var id = command.Parameters.Add("$id", SqliteType.Integer); var server = command.Parameters.Add("$server", SqliteType.Text);
        var subject = command.Parameters.Add("$subject", SqliteType.Text); var date = command.Parameters.Add("$date", SqliteType.Integer);
        for (var i = 1; i <= 100_000; i++)
        {
            id.Value = i; server.Value = "synthetic:" + i; subject.Value = i % 10 == 0 ? "Project planning review" : "Routine message"; date.Value = 1_700_000_000_000L + i;
            await command.ExecuteNonQueryAsync(token);
        }
    }); seed.Stop();
    var repository = new MessageRepository(writes, factory);
    var timings = new List<double>();
    for (var i = 0; i < 25; i++)
    {
        var watch = Stopwatch.StartNew(); var result = await repository.SearchAsync("planning", 100, accountId: 1); watch.Stop();
        if (result.Count != 100) throw new InvalidOperationException("Benchmark result mismatch.");
        if (i >= 5) timings.Add(watch.Elapsed.TotalMilliseconds);
    }
    var list = Stopwatch.StartNew(); _ = await repository.GetByFolderAsync(1, 100); list.Stop();
    var mutation = Stopwatch.StartNew();
    await writes.ExecuteAsync(async (connection, transaction, token) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE messages SET flags=1 WHERE id%100=0; DELETE FROM messages WHERE id%101=0; INSERT INTO messages_fts(messages_fts) VALUES('integrity-check');";
        if (keepFixture) command.CommandText = command.CommandText.Replace("DELETE FROM messages WHERE id%101=0;", "", StringComparison.Ordinal);
        await command.ExecuteNonQueryAsync(token);
    }); mutation.Stop(); timings.Sort();
    if (keepFixture)
    {
        await writes.ExecuteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = "INSERT INTO attachments(message_id,part_id,filename,mime_type,type_group,size,direction,sender_addr,received_utc) SELECT id,'mime:2','synthetic-report-' || id || '.pdf','application/pdf','pdf',65536,'received',from_addr,date_utc FROM messages WHERE id%4=0; UPDATE messages SET has_attachments=1 WHERE id IN (SELECT message_id FROM attachments);";
            await command.ExecuteNonQueryAsync(token);
        });
        await File.WriteAllTextAsync(Path.Combine(directory, "performance-fixture.txt"), "Waraka synthetic fixture; no credentials or live server configuration.");
    }
    var reopen = Stopwatch.StartNew(); await store.InitializeAsync(); reopen.Stop();
    var report = new
    {
        SchemaRows = 100000,
        SeedSeconds = seed.Elapsed.TotalSeconds,
        SearchMeanMs = timings.Average(),
        SearchP95Ms = timings[(int)Math.Ceiling(timings.Count * .95) - 1],
        FolderPageMs = list.Elapsed.TotalMilliseconds,
        UpdateDeleteIntegrityMs = mutation.Elapsed.TotalMilliseconds,
        ReopenSchemaMs = reopen.Elapsed.TotalMilliseconds,
        DatabaseBytes = new FileInfo(path).Length,
        ProcessWorkingSetBytes = Environment.WorkingSet,
        Scope = "Production SQLite schema/repositories; synthetic data. Does not measure UI startup, scrolling, native rendering, or concurrent server sync."
    };
    var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }); Console.WriteLine(json);
    var outputIndex = Array.IndexOf(args, "--output");
    if (outputIndex >= 0) { var output = Path.GetFullPath(args[outputIndex + 1]); Directory.CreateDirectory(Path.GetDirectoryName(output)!); await File.WriteAllTextAsync(output, json); }
}
finally { SqliteConnection.ClearAllPools(); if (!keepFixture) Directory.Delete(directory, true); }
