using App.Core.Calendar;
using App.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class LocalCalendarStore(SqliteConnectionFactory connections, SqliteWriteQueue writes) : ILocalCalendarStore
{
    public async Task<IReadOnlyList<LocalCalendar>> ListCalendarsAsync(CancellationToken token = default)
    {
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id,name,color FROM calendars WHERE is_local=1 AND account_id IS NULL ORDER BY id";
        await using var reader = await command.ExecuteReaderAsync(token); var result = new List<LocalCalendar>();
        while (await reader.ReadAsync(token)) result.Add(new(reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        return result;
    }
    public Task<long> CreateCalendarAsync(string name, string? color = null, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 512 || name.Any(char.IsControl) || color?.Length > 32) throw new ArgumentException(nameof(name));
        return writes.ExecuteAsync(async (connection, transaction, ct) =>
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = "INSERT INTO calendars(name,color,is_local) VALUES($name,$color,1); SELECT last_insert_rowid();";
            command.Parameters.AddWithValue("$name", name.Trim()); command.Parameters.AddWithValue("$color", (object?)color ?? DBNull.Value); return (long)(await command.ExecuteScalarAsync(ct))!;
        }, token);
    }
    public async Task<IReadOnlyList<StoredCalendarEvent>> ListEventsAsync(long calendarId, int limit = 500, int offset = 0, CancellationToken token = default)
    {
        if (limit is < 1 or > 500 || offset < 0) throw new ArgumentOutOfRangeException(nameof(limit));
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT e.id,e.uid,e.ical_text,e.summary,e.location,e.tzid,e.all_day FROM events e JOIN calendars c ON c.id=e.calendar_id
            WHERE c.id=$id AND c.is_local=1 AND c.account_id IS NULL ORDER BY e.id LIMIT $limit OFFSET $offset
            """;
        command.Parameters.AddWithValue("$id", calendarId); command.Parameters.AddWithValue("$limit", limit); command.Parameters.AddWithValue("$offset", offset);
        await using var reader = await command.ExecuteReaderAsync(token); var result = new List<StoredCalendarEvent>();
        string? Text(int i) => reader.IsDBNull(i) ? null : reader.GetString(i);
        while (await reader.ReadAsync(token)) result.Add(new(reader.GetInt64(0), calendarId, new(reader.GetString(1), reader.GetString(2), Text(3), Text(4), Text(5), reader.GetInt32(6) != 0)));
        return result;
    }
    public Task<long> SaveEventAsync(long calendarId, long? eventId, CalendarDocument document, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(document.Uid) || document.Uid.Length > 1024 || document.Raw.Length is 0 or > 1048576 || document.Summary?.Length > 4096 || document.Location?.Length > 4096) throw new ArgumentException(nameof(document));
        return writes.ExecuteAsync(async (connection, transaction, ct) =>
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = eventId is null
                ? "INSERT INTO events(calendar_id,uid,ical_text,summary,location,tzid,all_day) SELECT id,$uid,$raw,$summary,$location,$zone,$all FROM calendars WHERE id=$calendar AND is_local=1 AND account_id IS NULL RETURNING id"
                : "UPDATE events SET ical_text=$raw,summary=$summary,location=$location,tzid=$zone,all_day=$all WHERE id=$id AND uid=$uid AND calendar_id IN(SELECT id FROM calendars WHERE id=$calendar AND is_local=1 AND account_id IS NULL) RETURNING id";
            command.Parameters.AddWithValue("$id", (object?)eventId ?? DBNull.Value); command.Parameters.AddWithValue("$calendar", calendarId); command.Parameters.AddWithValue("$uid", document.Uid); command.Parameters.AddWithValue("$raw", document.Raw);
            command.Parameters.AddWithValue("$summary", (object?)document.Summary ?? DBNull.Value); command.Parameters.AddWithValue("$location", (object?)document.Location ?? DBNull.Value); command.Parameters.AddWithValue("$zone", (object?)document.TimeZoneId ?? DBNull.Value); command.Parameters.AddWithValue("$all", document.AllDay ? 1 : 0);
            return (long)(await command.ExecuteScalarAsync(ct) ?? throw new InvalidOperationException());
        }, token);
    }
    public Task<CalendarImportResult> ImportAsync(long calendarId, IReadOnlyList<CalendarDocument> documents, CancellationToken token = default)
    {
        if (documents.Count is 0 or > 500 || documents.Sum(d => (long)d.Raw.Length) > 8_388_608 || documents.Any(d => string.IsNullOrWhiteSpace(d.Uid) || d.Uid.Length > 1024 || d.Raw.Length is 0 or > 1_048_576 || d.Summary?.Length > 4096 || d.Location?.Length > 4096)) throw new ArgumentException(nameof(documents));
        return writes.ExecuteAsync(async (c, t, ct) =>
        {
            await using var cmd = c.CreateCommand(); cmd.Transaction = t; cmd.CommandText = "SELECT count(*) FROM calendars WHERE id=$calendar AND is_local=1 AND account_id IS NULL"; cmd.Parameters.AddWithValue("$calendar", calendarId); if ((long)(await cmd.ExecuteScalarAsync(ct))! != 1) throw new InvalidOperationException();
            var added = 0; var skipped = 0;
            foreach (var document in documents)
            {
                cmd.Parameters.Clear(); cmd.CommandText = "SELECT count(*) FROM events WHERE calendar_id=$calendar AND uid=$uid"; cmd.Parameters.AddWithValue("$calendar", calendarId); cmd.Parameters.AddWithValue("$uid", document.Uid); if ((long)(await cmd.ExecuteScalarAsync(ct))! > 0) { skipped++; continue; }
                cmd.CommandText = "INSERT INTO events(calendar_id,uid,ical_text,summary,location,tzid,all_day) VALUES($calendar,$uid,$raw,$summary,$location,$zone,$all)"; cmd.Parameters.AddWithValue("$raw", document.Raw); cmd.Parameters.AddWithValue("$summary", (object?)document.Summary ?? DBNull.Value); cmd.Parameters.AddWithValue("$location", (object?)document.Location ?? DBNull.Value); cmd.Parameters.AddWithValue("$zone", (object?)document.TimeZoneId ?? DBNull.Value); cmd.Parameters.AddWithValue("$all", document.AllDay ? 1 : 0); await cmd.ExecuteNonQueryAsync(ct); added++;
            }
            return new CalendarImportResult(added, skipped);
        }, token);
    }
    public Task DeleteEventAsync(long calendarId, long eventId, CancellationToken token = default) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "DELETE FROM events WHERE id=$id AND calendar_id IN(SELECT id FROM calendars WHERE id=$calendar AND is_local=1 AND account_id IS NULL)"; command.Parameters.AddWithValue("$id", eventId); command.Parameters.AddWithValue("$calendar", calendarId); await command.ExecuteNonQueryAsync(ct); return true;
    }, token);
}
