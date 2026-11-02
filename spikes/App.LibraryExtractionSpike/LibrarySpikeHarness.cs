using Microsoft.Data.Sqlite;
using App.Mail.Library;
using App.Calendar;
using App.Core.Library;
using App.Mail.Rendering;
using NodaTime;
using NodaTime.Text;
using System.Text.Json;
using System.Diagnostics;
using System.Globalization;

namespace App.LibrarySpike;

public static class LibrarySpikeHarness
{
    public static async Task<(bool Passed, string Report)> RunAsync(string? corpusPath = null)
    {
        var engine = new VersionedLibraryExtractor(new CalendarDocumentCodec()); var renderer = new SafeMessageRenderer(); using var corpus = JsonDocument.Parse(await File.ReadAllTextAsync(corpusPath ?? Path.Combine(AppContext.BaseDirectory, "corpus.json"))); var metrics = Enum.GetValues<LibraryKind>().ToDictionary(k => k, k => (Tp: 0, Fp: 0, Fn: 0)); var deterministic = true; var watch = Stopwatch.StartNew(); var details = new List<object>();
        foreach (var fixture in corpus.RootElement.EnumerateArray())
        {
            string? Text(string key) => fixture.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            var attachments = new List<LibraryAttachment>(); if (fixture.TryGetProperty("attachments", out var parts)) foreach (var part in parts.EnumerateArray()) attachments.Add(new(part.GetProperty("id").GetInt64(), part.GetProperty("fileName").GetString()!, part.GetProperty("contentType").GetString()));
            var input = new ParsedLibraryMessage(1, 1, "sender@example.test", "Example sender", Text("subject"), Instant.FromUtc(2026, 11, 1, 0, 0), Text("text") ?? "", "", [], attachments); var prepared = LibraryMessageParser.Prepare(input, Text("html"), renderer); var output = engine.Extract(prepared); deterministic &= JsonSerializer.Serialize(output) == JsonSerializer.Serialize(engine.Extract(prepared)); var unmatched = output.Items.ToList(); var missed = 0;
            foreach (var expected in fixture.GetProperty("expected").EnumerateArray())
            {
                var kind = Enum.Parse<LibraryKind>(expected.GetProperty("kind").GetString()!); var candidate = unmatched.FirstOrDefault(item => item.Kind == kind && expected.EnumerateObject().All(field => field.Name == "kind" || Matches(item.Payload, field))); var previous = metrics[kind]; if (candidate is null) { metrics[kind] = (previous.Tp, previous.Fp, previous.Fn + 1); missed++; } else { metrics[kind] = (previous.Tp + 1, previous.Fp, previous.Fn); unmatched.Remove(candidate); }
            }
            foreach (var extra in unmatched) { var previous = metrics[extra.Kind]; metrics[extra.Kind] = (previous.Tp, previous.Fp + 1, previous.Fn); }
            details.Add(new { Name = Text("name"), Expected = fixture.GetProperty("expected").GetArrayLength(), Actual = output.Items.Count, FalsePositive = unmatched.Count, FalseNegative = missed });
        }
        var limitsPassed = true; var blank = new ParsedLibraryMessage(1, 1, "fixture@example.test", null, null, Instant.FromUtc(2026, 11, 1, 0, 0), "", "", [], []);
        foreach (var input in new[] { blank with { Text = new string('a', 1_048_577) }, blank with { Text = string.Join(' ', Enumerable.Range(0, 257).Select(i => "https://example.test/" + i)) } })
        {
            try { engine.Extract(input); limitsPassed = false; } catch (ExtractionLimitException) { }
        }
        try { LibraryMessageParser.Prepare(blank, string.Concat(Enumerable.Repeat("<br>", 10001)), renderer); limitsPassed = false; } catch (ExtractionLimitException) { }
        using (var stop = new CancellationTokenSource()) { stop.Cancel(); try { engine.Extract(blank, stop.Token); limitsPassed = false; } catch (OperationCanceledException) { } }
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); listener.Start(); bool noFetch;
        try { var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port; var input = LibraryMessageParser.Prepare(blank, $"<img src='http://127.0.0.1:{port}/pixel'><script src='http://127.0.0.1:{port}/code'></script><iframe src='http://127.0.0.1:{port}/frame'></iframe>", renderer); engine.Extract(input); await Task.Delay(100); noFetch = !listener.Pending(); } finally { listener.Stop(); }
        var statePreserved = await ReconciliationProofAsync();
        var report = new { Corpus = "synthetic-only", Fixtures = details.Count, Deterministic = deterministic, LimitsPassed = limitsPassed, NoFetch = noFetch, StatePreserved = statePreserved, ElapsedMilliseconds = watch.ElapsedMilliseconds, Metrics = metrics.ToDictionary(p => p.Key.ToString(), p => new { TruePositive = p.Value.Tp, FalsePositive = p.Value.Fp, FalseNegative = p.Value.Fn, Precision = p.Value.Tp + p.Value.Fp == 0 ? 1m : (decimal)p.Value.Tp / (p.Value.Tp + p.Value.Fp), Recall = p.Value.Tp + p.Value.Fn == 0 ? 1m : (decimal)p.Value.Tp / (p.Value.Tp + p.Value.Fn) }), Details = details }; return (deterministic && limitsPassed && noFetch && statePreserved && metrics.Values.All(r => r.Fp == 0 && r.Fn == 0), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

    }
    static bool Matches(LibraryPayload payload, JsonProperty expected)
    {
        var actual = expected.Name switch { "value" => payload.Value, "url" => payload.Url, "currency" => payload.Currency, "amount" => payload.Amount?.ToString(CultureInfo.InvariantCulture), "identifier" => payload.Identifier, "provider" => payload.Provider, "category" => payload.Category, "timeZoneId" => payload.TimeZoneId, "start" => payload.Start is { } start ? LocalDateTimePattern.ExtendedIso.Format(start) : null, "end" => payload.End is { } end ? LocalDateTimePattern.ExtendedIso.Format(end) : null, "needsReview" => payload.NeedsReview ? "true" : "false", "amountUncertain" => payload.AmountUncertain ? "true" : "false", "linkTextMismatch" => payload.LinkTextMismatch ? "true" : "false", "date" => payload.Date is { } date ? LocalDatePattern.Iso.Format(date) : null, "attachmentId" => payload.AttachmentId?.ToString(CultureInfo.InvariantCulture), _ => null }; var wanted = expected.Value.ValueKind == JsonValueKind.String ? expected.Value.GetString() : expected.Value.GetRawText(); return actual == wanted;
    }

    static async Task<bool> ReconciliationProofAsync()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync(); await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys=ON; CREATE TABLE accounts(id INTEGER PRIMARY KEY);CREATE TABLE sources(id INTEGER PRIMARY KEY,account_id INTEGER REFERENCES accounts(id) ON DELETE CASCADE,body_local INTEGER);CREATE TABLE items(source_id INTEGER REFERENCES sources(id) ON DELETE CASCADE,stable_key TEXT,base_payload TEXT,corrections TEXT,dismissed INTEGER DEFAULT 0,version INTEGER,PRIMARY KEY(source_id,stable_key));CREATE TRIGGER body_evicted AFTER UPDATE OF body_local ON sources WHEN NEW.body_local=0 BEGIN UPDATE items SET base_payload=NULL WHERE source_id=NEW.id;END;INSERT INTO accounts VALUES(1);INSERT INTO sources VALUES(1,1,1);INSERT INTO items(source_id,stable_key,base_payload,version)VALUES(1,'receipt','{\"amount\":\"9007199254740993.01\",\"currency\":\"USD\"}',1),(1,'code:text:17','{\"value\":\"123456\"}',1);UPDATE items SET corrections='{\"amount\":\"12.34\"}' WHERE stable_key='receipt';UPDATE items SET dismissed=1 WHERE stable_key='code:text:17';INSERT INTO items(source_id,stable_key,base_payload,version)VALUES(1,'receipt','{\"amount\":\"999.99\",\"currency\":\"USD\"}',2)ON CONFLICT(source_id,stable_key)DO UPDATE SET base_payload=excluded.base_payload,version=excluded.version;"; await command.ExecuteNonQueryAsync();
        command.CommandText = "SELECT json_extract(json_patch(base_payload,corrections),'$.amount') FROM items WHERE stable_key='receipt'"; if (await command.ExecuteScalarAsync() as string != "12.34") return false;
        command.CommandText = "SELECT json_extract('{\"amount\":\"9007199254740993.01\"}','$.amount')"; if (decimal.Parse((string)(await command.ExecuteScalarAsync())!, CultureInfo.InvariantCulture) != 9007199254740993.01m) return false;
        command.CommandText = "UPDATE sources SET body_local=0;SELECT count(*) FROM items WHERE base_payload IS NOT NULL"; if ((long)(await command.ExecuteScalarAsync())! != 0) return false;
        command.CommandText = "SELECT count(*) FROM items WHERE corrections IS NOT NULL OR dismissed=1"; if ((long)(await command.ExecuteScalarAsync())! != 2) return false;
        command.CommandText = "DELETE FROM accounts WHERE id=1;SELECT count(*) FROM items"; return (long)(await command.ExecuteScalarAsync())! == 0;
    }

}
