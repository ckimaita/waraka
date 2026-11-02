using App.Core.Calendar;
using App.Core.Time;
using App.Data.Repositories;
using NodaTime;
using System.Globalization;
namespace App.Sync;

public sealed class CalendarReminderWorker(ILocalCalendarStore store, ICalendarDocumentCodec codec, CalendarReminderRepository reminders, ICalendarReminderNotifier notifier, IAppClock clock) : ICalendarReminderWorker
{
    public async Task ProcessAsync(CancellationToken token = default)
    {
        if (!await reminders.IsEnabledAsync(token)) return; var now = clock.GetCurrentInstant(); var calendars = await store.ListCalendarsAsync(token); if (calendars.Count == 0) return;
        long calendarId = 0; var offset = 0; var cursor = (await reminders.CursorAsync(token))?.Split(':'); if (cursor is { Length: 2 }) { long.TryParse(cursor[0], NumberStyles.None, CultureInfo.InvariantCulture, out calendarId); int.TryParse(cursor[1], NumberStyles.None, CultureInfo.InvariantCulture, out offset); if (offset < 0) offset = 0; }
        var chosen = calendars.FirstOrDefault(c => c.Id == calendarId) ?? calendars[0]; var page = await store.ListEventsAsync(chosen.Id, 25, offset, token); var watch = System.Diagnostics.Stopwatch.StartNew(); var processed = 0;
        foreach (var item in page)
        {
            token.ThrowIfCancellationRequested(); if (watch.Elapsed > TimeSpan.FromSeconds(8)) break;
            try { var scheduled = codec.Reminders(item.Document, now - Duration.FromDays(1), now + Duration.FromDays(7), DateTimeZoneProviders.Tzdb.GetSystemDefault().Id, token); await reminders.ScheduleAsync(item, scheduled, now, codec.HasUnsupportedReminders(item.Document), token); }
            catch (Exception e) when (e is ArgumentException or FormatException or InvalidOperationException or OverflowException or System.Runtime.Serialization.SerializationException) { await reminders.ScheduleAsync(item, [], now, true, token); }
            processed++; await reminders.CursorAsync(chosen.Id, offset + processed, token);
        }
        if (processed == page.Count && page.Count < 25) { var next = calendars.FirstOrDefault(c => c.Id > chosen.Id) ?? calendars[0]; await reminders.CursorAsync(next.Id, 0, token); }
        if (!notifier.IsAvailable) return; var claims = await reminders.ClaimAsync(now, token); if (claims.Count == 0) return; var valid = await reminders.ValidateAsync(claims, token); var invalid = claims.Except(valid).ToArray(); await reminders.CompleteAsync(invalid, ReminderRequestResult.Unavailable, now, token);
        if (valid.Count == 0) return; ReminderRequestResult result;
        try { result = await notifier.RequestAsync(valid.Count, token); } catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; } catch { result = ReminderRequestResult.Failed; }
        await reminders.CompleteAsync(valid, result, clock.GetCurrentInstant(), token);
    }
}
