using System.Text.Json;
using App.Core.Contacts;
using App.Core.Time;
using App.Data.Sqlite;
using Microsoft.Data.Sqlite;
using NodaTime;

namespace App.Data.Repositories;

public sealed record ContactCaptureJob(long Id, long AccountId, string Kind, long? MessageId, long? OutboxId, byte[]? Headers, long CreatedUtc);
public sealed class AutomaticContactRepository(SqliteConnectionFactory connections, SqliteWriteQueue writes, IAppClock clock) : IAutomaticContactSettings
{
    public async Task<AutomaticContactSettings> GetAsync(CancellationToken token = default)
    {
        await using (var read = await connections.OpenAsync(token))
        {
            await using var query = read.CreateCommand(); query.CommandText = "SELECT enabled,enabled_since_utc,generic_parts_json FROM contact_capture_settings WHERE id=1";
            await using var reader = await query.ExecuteReaderAsync(token); if (!await reader.ReadAsync(token)) return new(false, Instant.FromUnixTimeMilliseconds(0), AutomaticContactPolicy.DefaultExcludedParts); if (!reader.IsDBNull(1)) return Settings(reader.GetBoolean(0), reader.GetInt64(1), reader.GetString(2));
        }
        await writes.ExecuteAsync(async (c, t, ct) =>
        {
            await using var cmd = c.CreateCommand(); cmd.Transaction = t; cmd.CommandText = "UPDATE contact_capture_settings SET enabled_since_utc=$now,generic_parts_json=$parts WHERE id=1 AND enabled_since_utc IS NULL";
            cmd.Parameters.AddWithValue("$now", clock.GetCurrentInstant().ToUnixTimeMilliseconds()); cmd.Parameters.AddWithValue("$parts", JsonSerializer.Serialize(AutomaticContactPolicy.DefaultExcludedParts)); await cmd.ExecuteNonQueryAsync(ct);
        }, token);
        return await GetAsync(token);
    }
    private static AutomaticContactSettings Settings(bool enabled, long since, string json)
    {
        try { return new(enabled, Instant.FromUnixTimeMilliseconds(since), Parts(JsonSerializer.Deserialize<string[]>(json) ?? throw new ArgumentException())); }
        catch (Exception e) when (e is JsonException or ArgumentException or OverflowException) { return new(false, Instant.FromUnixTimeMilliseconds(0), AutomaticContactPolicy.DefaultExcludedParts); }
    }
    private static string[] Parts(IReadOnlyList<string> values)
    {
        if (values.Count > 100 || values.Any(p => p is null || p.Length is 0 or > 64 || p.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))) throw new ArgumentException("ContactsCaptureInvalidRules");
        return values.Select(p => p.ToLowerInvariant()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }
    public async Task SaveAsync(bool enabled, IReadOnlyList<string> excludedLocalParts, CancellationToken token = default)
    {
        var parts = Parts(excludedLocalParts); await GetAsync(token);
        await writes.ExecuteAsync(async (c, t, ct) =>
        {
            await using var cmd = c.CreateCommand(); cmd.Transaction = t; cmd.CommandText = "UPDATE contact_capture_settings SET enabled_since_utc=CASE WHEN enabled=0 AND $enabled=1 THEN $now ELSE enabled_since_utc END,enabled=$enabled,generic_parts_json=$parts WHERE id=1";
            cmd.Parameters.AddWithValue("$enabled", enabled ? 1 : 0); cmd.Parameters.AddWithValue("$now", clock.GetCurrentInstant().ToUnixTimeMilliseconds()); cmd.Parameters.AddWithValue("$parts", JsonSerializer.Serialize(parts)); if (await cmd.ExecuteNonQueryAsync(ct) != 1) throw new InvalidOperationException("Contact capture settings are unavailable.");
        }, token);
    }
    public async Task<bool> HasPendingAsync(long account, CancellationToken token = default)
    {
        await using var c = await connections.OpenAsync(token); await using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT EXISTS(SELECT 1 FROM contact_capture_jobs WHERE account_id=$account AND state='pending')"; cmd.Parameters.AddWithValue("$account", account); return (long)(await cmd.ExecuteScalarAsync(token))! > 0;
    }
    public async Task<IReadOnlyList<ContactCaptureJob>> PendingAsync(long account, CancellationToken token = default)
    {
        await using var c = await connections.OpenAsync(token); await using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT j.id,j.kind,j.message_id,j.outbox_id,substr(o.raw_mime,1,65536),j.created_utc FROM contact_capture_jobs j LEFT JOIN outbox o ON o.id=j.outbox_id WHERE j.account_id=$account AND j.state='pending' ORDER BY j.id LIMIT 25"; cmd.Parameters.AddWithValue("$account", account);
        await using var reader = await cmd.ExecuteReaderAsync(token); var result = new List<ContactCaptureJob>(); while (await reader.ReadAsync(token)) result.Add(new(reader.GetInt64(0), account, reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetInt64(2), reader.IsDBNull(3) ? null : reader.GetInt64(3), reader.IsDBNull(4) ? null : (byte[])reader[4], reader.GetInt64(5))); return result;
    }
    public Task ApplyAsync(ContactCaptureJob job, IReadOnlyList<ContactCandidate> outgoing, CancellationToken token = default) => writes.ExecuteAsync(async (c, t, ct) =>
    {
        await using var cmd = c.CreateCommand(); cmd.Transaction = t;
        cmd.CommandText = "SELECT count(*) FROM contact_capture_jobs WHERE id=$id AND account_id=$account AND state='pending'"; cmd.Parameters.AddWithValue("$id", job.Id); cmd.Parameters.AddWithValue("$account", job.AccountId); if ((long)(await cmd.ExecuteScalarAsync(ct))! != 1) return;
        cmd.Parameters.Clear(); cmd.CommandText = "SELECT enabled,enabled_since_utc,generic_parts_json FROM contact_capture_settings WHERE id=1"; AutomaticContactSettings settings;
        await using (var reader = await cmd.ExecuteReaderAsync(ct)) { if (!await reader.ReadAsync(ct) || reader.IsDBNull(1)) return; settings = Settings(reader.GetBoolean(0), reader.GetInt64(1), reader.GetString(2)); }
        var deferred = false; var candidates = new List<ContactCandidate>(); var origin = job.Kind == "incoming" ? ContactOrigins.AutomaticIncoming : ContactOrigins.AutomaticOutgoing;
        if (settings.Enabled && job.CreatedUtc >= settings.EnabledSince.ToUnixTimeMilliseconds())
        {
            if (job.Kind == "incoming")
            {
                cmd.Parameters.Clear(); cmd.CommandText = "SELECT m.from_addr,m.from_name,m.contact_capture_facts,m.received_utc FROM messages m JOIN folders f ON f.id=m.folder_id WHERE m.id=$message AND f.account_id=$account AND m.received_utc >= (SELECT created_utc FROM accounts WHERE id=$account) AND (m.flags&24)=0 AND COALESCE(lower(f.role),'') NOT IN('sent','drafts','junk','trash')"; cmd.Parameters.AddWithValue("$message", (object?)job.MessageId ?? DBNull.Value); cmd.Parameters.AddWithValue("$account", job.AccountId);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                if (await reader.ReadAsync(ct) && !reader.IsDBNull(0) && !reader.IsDBNull(2) && !reader.IsDBNull(3) && reader.GetInt64(3) >= settings.EnabledSince.ToUnixTimeMilliseconds())
                {
                    ContactCaptureFacts? facts = null; try { facts = JsonSerializer.Deserialize<ContactCaptureFacts>(reader.GetString(2)); } catch (JsonException) { }
                    if (facts?.Known != true) deferred = true;
                    if (facts?.Eligible == true) candidates.Add(new(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1)));
                }
            }
            else if (job.Kind == "outgoing" && outgoing.Count <= 256)
            {
                cmd.Parameters.Clear(); cmd.CommandText = "SELECT substr(raw_mime,1,65536) FROM outbox WHERE id=$outbox AND account_id=$account AND state='sent' AND submitted_utc IS NOT NULL"; cmd.Parameters.AddWithValue("$outbox", (object?)job.OutboxId ?? DBNull.Value); cmd.Parameters.AddWithValue("$account", job.AccountId);
                if (await cmd.ExecuteScalarAsync(ct) is byte[] current && job.Headers is { } expected && current.AsSpan().SequenceEqual(expected)) candidates.AddRange(outgoing);
            }
        }
        var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase); cmd.Parameters.Clear(); cmd.CommandText = "SELECT email FROM accounts"; await using (var reader = await cmd.ExecuteReaderAsync(ct)) while (await reader.ReadAsync(ct)) own.Add(reader.GetString(0));
        foreach (var candidate in candidates.DistinctBy(x => AutomaticContactPolicy.Normalize(x.Address)))
        {
            var address = AutomaticContactPolicy.Normalize(candidate.Address);
            if (address.Length is 0 or > 320 || address.Any(char.IsControl) || !LocalContactStore.ValidAddress(address) || own.Contains(address) || AutomaticContactPolicy.IsGeneric(address, settings.ExcludedLocalParts)) continue;
            cmd.Parameters.Clear(); cmd.CommandText = "SELECT count(*) FROM contact_capture_suppressions WHERE address=$address"; cmd.Parameters.AddWithValue("$address", address); if ((long)(await cmd.ExecuteScalarAsync(ct))! > 0) continue;
            var matches = new List<(long Id, int Origins, bool Personal)>(); cmd.Parameters.Clear(); cmd.CommandText = "SELECT DISTINCT c.id,c.origins,c.is_local=1 AND c.account_id IS NULL FROM contacts c JOIN contact_emails e ON e.contact_id=c.id WHERE COALESCE(e.normalized_addr,lower(e.addr))=$address AND ((c.is_local=1 AND c.account_id IS NULL) OR c.account_id=$account)"; cmd.Parameters.AddWithValue("$address", address); cmd.Parameters.AddWithValue("$account", job.AccountId);
            await using (var reader = await cmd.ExecuteReaderAsync(ct)) while (await reader.ReadAsync(ct)) matches.Add((reader.GetInt64(0), reader.GetInt32(1), reader.GetBoolean(2)));
            long id;
            if (matches.Count == 0)
            {
                var name = string.IsNullOrWhiteSpace(candidate.Name) || candidate.Name.Length > 512 || candidate.Name.Any(char.IsControl) ? address : candidate.Name.Trim();
                cmd.Parameters.Clear(); cmd.CommandText = "INSERT INTO contacts(uid,display_name,is_local,origins,reviewed) VALUES($uid,$name,1,$origin,0); SELECT last_insert_rowid();"; cmd.Parameters.AddWithValue("$uid", Guid.NewGuid().ToString("N")); cmd.Parameters.AddWithValue("$name", name); cmd.Parameters.AddWithValue("$origin", (int)origin); id = (long)(await cmd.ExecuteScalarAsync(ct))!;
                cmd.Parameters.Clear(); cmd.CommandText = "INSERT INTO contact_emails(contact_id,addr,normalized_addr) VALUES($id,$address,$address)"; cmd.Parameters.AddWithValue("$id", id); cmd.Parameters.AddWithValue("$address", address); await cmd.ExecuteNonQueryAsync(ct);
            }
            else
            {
                if (matches.Count != 1) continue; id = matches[0].Id;
                // Observing correspondence must not turn a manual/imported/synced person into an auto-created contact.
                if (matches[0].Personal && (matches[0].Origins & 12) != 0 && (matches[0].Origins & 19) == 0)
                {
                    cmd.Parameters.Clear(); cmd.CommandText = "UPDATE contacts SET origins=origins|$origin WHERE id=$id"; cmd.Parameters.AddWithValue("$origin", (int)origin); cmd.Parameters.AddWithValue("$id", id); await cmd.ExecuteNonQueryAsync(ct);
                }
            }
            cmd.Parameters.Clear(); cmd.CommandText = "INSERT OR IGNORE INTO contact_capture_sources(contact_id,account_id,origin) VALUES($id,$account,$origin)"; cmd.Parameters.AddWithValue("$id", id); cmd.Parameters.AddWithValue("$account", job.AccountId); cmd.Parameters.AddWithValue("$origin", (int)origin); await cmd.ExecuteNonQueryAsync(ct);
        }
        cmd.Parameters.Clear(); cmd.CommandText = "UPDATE contact_capture_jobs SET state=$state WHERE id=$id AND account_id=$account"; cmd.Parameters.AddWithValue("$state", deferred ? "unknown" : "done"); cmd.Parameters.AddWithValue("$id", job.Id); cmd.Parameters.AddWithValue("$account", job.AccountId); await cmd.ExecuteNonQueryAsync(ct);
    }, token);
}
