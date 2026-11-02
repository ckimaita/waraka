using App.Core.Calendar;
using App.Data.Sqlite;
using NodaTime;
using System.Security.Cryptography;
using System.Text;
namespace App.Data.Repositories;

public sealed record ReminderClaim(long Id, string Hash);
public sealed class CalendarReminderRepository(SqliteConnectionFactory connections, SqliteWriteQueue writes) : ICalendarReminderSettings
{
    private static string Hash(string raw) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    private async Task<string?> SettingAsync(string key, CancellationToken token) { await using var c = await connections.OpenAsync(token); await using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT value FROM settings WHERE key=$key"; cmd.Parameters.AddWithValue("$key", key); return await cmd.ExecuteScalarAsync(token) as string; }
    public async Task<bool> IsEnabledAsync(CancellationToken token = default) => (await SettingAsync("calendar.reminders.enabled", token)) is null or "on";
    private Task SetAsync(string key, string value, CancellationToken token) => writes.ExecuteAsync(async (c, t, ct) => { await using var cmd = c.CreateCommand(); cmd.Transaction = t; cmd.CommandText = "INSERT INTO settings(key,value) VALUES($key,$value) ON CONFLICT(key) DO UPDATE SET value=excluded.value"; cmd.Parameters.AddWithValue("$key", key); cmd.Parameters.AddWithValue("$value", value); await cmd.ExecuteNonQueryAsync(ct); }, token);
    public Task SetEnabledAsync(bool enabled, CancellationToken token = default) => SetAsync("calendar.reminders.enabled", enabled ? "on" : "off", token);
    public Task<string?> CursorAsync(CancellationToken token) => SettingAsync("calendar.reminders.cursor", token);
    public Task CursorAsync(long calendar, int offset, CancellationToken token) => SetAsync("calendar.reminders.cursor", $"{calendar.ToString(System.Globalization.CultureInfo.InvariantCulture)}:{offset.ToString(System.Globalization.CultureInfo.InvariantCulture)}", token);
    public Task ScheduleAsync(StoredCalendarEvent item, IReadOnlyList<CalendarReminderInstance> reminders, Instant now, bool unsupported = false, CancellationToken token = default)
    {
        if (reminders.Count > 1000 || reminders.Any(r => r.Key.Length > 2048)) throw new ArgumentException(nameof(reminders)); var hash = Hash(item.Document.Raw);
        return writes.ExecuteAsync(async (c, t, ct) =>
        {
            await using var cmd = c.CreateCommand(); cmd.Transaction = t; cmd.CommandText = "SELECT count(*) FROM events e JOIN calendars c ON c.id=e.calendar_id WHERE e.id=$event AND c.is_local=1 AND c.account_id IS NULL AND e.ical_text=$raw"; cmd.Parameters.AddWithValue("$event", item.Id); cmd.Parameters.AddWithValue("$raw", item.Document.Raw); if ((long)(await cmd.ExecuteScalarAsync(ct))! != 1) return;
            var keys = reminders.Select(r => r.Key).ToHashSet(StringComparer.Ordinal); if (unsupported) keys.Add("unsupported"); var obsolete = new List<long>(); cmd.Parameters.Clear(); cmd.CommandText = "SELECT id,occurrence_key,due_utc FROM calendar_reminders WHERE event_id=$event"; cmd.Parameters.AddWithValue("$event", item.Id);
            await using (var reader = await cmd.ExecuteReaderAsync(ct)) while (await reader.ReadAsync(ct)) if (!keys.Contains(reader.GetString(1)) && (reader.GetInt64(2) >= (now - Duration.FromDays(1)).ToUnixTimeMilliseconds() || reader.GetString(1) == "unsupported")) obsolete.Add(reader.GetInt64(0));
            foreach (var id in obsolete) { cmd.Parameters.Clear(); cmd.CommandText = "DELETE FROM calendar_reminders WHERE id=$id"; cmd.Parameters.AddWithValue("$id", id); await cmd.ExecuteNonQueryAsync(ct); }
            foreach (var reminder in reminders)
            {
                cmd.Parameters.Clear(); cmd.CommandText = "INSERT INTO calendar_reminders(event_id,occurrence_key,due_utc,doc_hash) VALUES($event,$key,$due,$hash) ON CONFLICT(event_id,occurrence_key) DO UPDATE SET doc_hash=excluded.doc_hash,state=CASE WHEN calendar_reminders.due_utc<>excluded.due_utc THEN CASE WHEN excluded.due_utc>=$now THEN 'pending' ELSE 'missed' END WHEN calendar_reminders.state='stale' THEN 'pending' ELSE calendar_reminders.state END,attempts=CASE WHEN calendar_reminders.due_utc<>excluded.due_utc THEN 0 ELSE calendar_reminders.attempts END,retry_utc=CASE WHEN calendar_reminders.due_utc<>excluded.due_utc THEN 0 ELSE calendar_reminders.retry_utc END,due_utc=excluded.due_utc"; cmd.Parameters.AddWithValue("$event", item.Id); cmd.Parameters.AddWithValue("$key", reminder.Key); cmd.Parameters.AddWithValue("$due", reminder.Due.ToUnixTimeMilliseconds()); cmd.Parameters.AddWithValue("$hash", hash); cmd.Parameters.AddWithValue("$now", now.ToUnixTimeMilliseconds()); await cmd.ExecuteNonQueryAsync(ct);
            }
            if (unsupported) { cmd.Parameters.Clear(); cmd.CommandText = "INSERT INTO calendar_reminders(event_id,occurrence_key,due_utc,doc_hash,state) VALUES($event,'unsupported',$now,$hash,'unsupported') ON CONFLICT(event_id,occurrence_key) DO UPDATE SET doc_hash=excluded.doc_hash"; cmd.Parameters.AddWithValue("$event", item.Id); cmd.Parameters.AddWithValue("$now", now.ToUnixTimeMilliseconds()); cmd.Parameters.AddWithValue("$hash", hash); await cmd.ExecuteNonQueryAsync(ct); }
        }, token);
    }
    public Task<IReadOnlyList<ReminderClaim>> ClaimAsync(Instant now, CancellationToken token = default) => writes.ExecuteAsync<IReadOnlyList<ReminderClaim>>(async (c, t, ct) =>
    {
        await using var cmd = c.CreateCommand(); cmd.Transaction = t; var current = now.ToUnixTimeMilliseconds(); cmd.CommandText = "UPDATE calendar_reminders SET state='uncertain' WHERE state='claimed' AND lease_until_utc<$now; UPDATE calendar_reminders SET state='missed' WHERE state IN('pending','failed') AND due_utc<$old; DELETE FROM calendar_reminders WHERE due_utc<$retention"; cmd.Parameters.AddWithValue("$now", current); cmd.Parameters.AddWithValue("$old", (now - Duration.FromDays(1)).ToUnixTimeMilliseconds()); cmd.Parameters.AddWithValue("$retention", (now - Duration.FromDays(30)).ToUnixTimeMilliseconds()); await cmd.ExecuteNonQueryAsync(ct);
        cmd.Parameters.Clear(); cmd.CommandText = "SELECT value FROM settings WHERE key='calendar.reminders.enabled'"; if (await cmd.ExecuteScalarAsync(ct) is string enabled && enabled != "on") return [];
        cmd.CommandText = "SELECT r.id,r.doc_hash,e.ical_text FROM calendar_reminders r JOIN events e ON e.id=r.event_id JOIN calendars c ON c.id=e.calendar_id WHERE c.is_local=1 AND c.account_id IS NULL AND r.state IN('pending','failed') AND r.attempts<3 AND r.due_utc<=$now AND r.due_utc>=$old AND r.retry_utc<=$now ORDER BY r.due_utc,r.id LIMIT 25"; cmd.Parameters.AddWithValue("$now", current); cmd.Parameters.AddWithValue("$old", (now - Duration.FromDays(1)).ToUnixTimeMilliseconds()); var rows = new List<(long Id, string Hash, bool Current)>(); await using (var reader = await cmd.ExecuteReaderAsync(ct)) while (await reader.ReadAsync(ct)) rows.Add((reader.GetInt64(0), reader.GetString(1), reader.GetString(1) == Hash(reader.GetString(2)))); var claims = new List<ReminderClaim>();
        foreach (var row in rows) { cmd.Parameters.Clear(); cmd.CommandText = "UPDATE calendar_reminders SET state=$state,attempts=attempts+$attempt,lease_until_utc=$lease WHERE id=$id"; cmd.Parameters.AddWithValue("$id", row.Id); cmd.Parameters.AddWithValue("$state", row.Current ? "claimed" : "stale"); cmd.Parameters.AddWithValue("$attempt", row.Current ? 1 : 0); cmd.Parameters.AddWithValue("$lease", (now + Duration.FromMinutes(5)).ToUnixTimeMilliseconds()); await cmd.ExecuteNonQueryAsync(ct); if (row.Current) claims.Add(new(row.Id, row.Hash)); }
        return claims;
    }, token);
    public async Task<IReadOnlyList<ReminderClaim>> ValidateAsync(IReadOnlyList<ReminderClaim> claims, CancellationToken token)
    {
        if (!await IsEnabledAsync(token)) return []; await using var c = await connections.OpenAsync(token); var valid = new List<ReminderClaim>();
        foreach (var claim in claims) { await using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT e.ical_text FROM calendar_reminders r JOIN events e ON e.id=r.event_id JOIN calendars c ON c.id=e.calendar_id WHERE r.id=$id AND r.state='claimed' AND r.doc_hash=$hash AND c.is_local=1 AND c.account_id IS NULL"; cmd.Parameters.AddWithValue("$id", claim.Id); cmd.Parameters.AddWithValue("$hash", claim.Hash); if (await cmd.ExecuteScalarAsync(token) is string raw && Hash(raw) == claim.Hash) valid.Add(claim); }
        return valid;
    }
    public Task CompleteAsync(IReadOnlyList<ReminderClaim> claims, ReminderRequestResult result, Instant now, CancellationToken token = default) => writes.ExecuteAsync(async (c, t, ct) =>
    {
        foreach (var claim in claims) { await using var cmd = c.CreateCommand(); cmd.Transaction = t; cmd.CommandText = "UPDATE calendar_reminders SET state=$state,retry_utc=$retry,lease_until_utc=0,attempts=MAX(0,attempts-$restore) WHERE id=$id AND state='claimed' AND doc_hash=$hash"; cmd.Parameters.AddWithValue("$id", claim.Id); cmd.Parameters.AddWithValue("$hash", claim.Hash); cmd.Parameters.AddWithValue("$state", result == ReminderRequestResult.Requested ? "requested" : result == ReminderRequestResult.Unavailable ? "pending" : "failed"); cmd.Parameters.AddWithValue("$restore", result == ReminderRequestResult.Unavailable ? 1 : 0); cmd.Parameters.AddWithValue("$retry", (now + Duration.FromMinutes(1)).ToUnixTimeMilliseconds()); await cmd.ExecuteNonQueryAsync(ct); }
    }, token);
    public async Task<IReadOnlyList<CalendarReminderRow>> ListAsync(CancellationToken token = default)
    {
        await using var c = await connections.OpenAsync(token); await using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT r.id,r.event_id,e.summary,r.due_utc,r.state FROM calendar_reminders r JOIN events e ON e.id=r.event_id JOIN calendars c ON c.id=e.calendar_id WHERE c.is_local=1 AND c.account_id IS NULL ORDER BY CASE WHEN r.state IN('failed','uncertain','unsupported','missed') THEN 0 WHEN r.state IN('pending','claimed') THEN 1 ELSE 2 END,CASE WHEN r.state IN('pending','claimed') THEN r.due_utc ELSE -r.due_utc END LIMIT 20"; await using var reader = await cmd.ExecuteReaderAsync(token); var rows = new List<CalendarReminderRow>(); while (await reader.ReadAsync(token)) rows.Add(new(reader.GetInt64(0), reader.GetInt64(1), reader.IsDBNull(2) ? null : reader.GetString(2), Instant.FromUnixTimeMilliseconds(reader.GetInt64(3)), reader.GetString(4))); return rows;
    }
}
