using App.Calendar;
using App.Core.Calendar;
using App.Core.Time;
using App.Data;
using App.Data.Repositories;
using App.Data.Sqlite;
using App.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;
namespace App.IntegrationTests;

public sealed class CalendarReminderTests : IAsyncLifetime
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "waraka-reminder-" + Guid.NewGuid().ToString("N") + ".db"); private ServiceProvider services = null!; private readonly Clock clock = new(); private readonly Notifier notifier = new(); private readonly CalendarDocumentCodec codec = new(); private long calendar;
    private T Get<T>() where T : notnull => services.GetRequiredService<T>(); private CalendarReminderRepository Repository => Get<CalendarReminderRepository>(); private ILocalCalendarStore Store => Get<ILocalCalendarStore>(); private CalendarReminderWorker Worker() => new(Store, codec, Repository, notifier, clock);
    public async Task InitializeAsync() { var collection = new ServiceCollection(); collection.AddMailtreeData(path); services = collection.BuildServiceProvider(); await Get<SqliteDatabase>().InitializeAsync(); calendar = await Store.CreateCalendarAsync("Fixture"); }
    private CalendarDocument Document(string uid = "fixture", int? lead = 15) { var start = clock.Now.InUtc().LocalDateTime.PlusMinutes(15); return codec.Create(new("Appointment", null, null, start, start.PlusHours(1), "UTC", ReminderMinutes: lead), uid); }
    private Task<long> Save(CalendarDocument? document = null) => Store.SaveEventAsync(calendar, null, document ?? Document());
    [Fact]
    public async Task WorkerRequestsOnceAcrossRestartAndPauseDoesNotEraseEventAlarms()
    {
        await Save(); await Worker().ProcessAsync(); Assert.Equal([1], notifier.Counts); Assert.Equal("requested", Assert.Single(await Repository.ListAsync()).State);
        await Worker().ProcessAsync(); Assert.Single(notifier.Counts); await Repository.SetEnabledAsync(false); await Save(Document("second")); await Worker().ProcessAsync(); Assert.Single(notifier.Counts); await Repository.SetEnabledAsync(true); await Worker().ProcessAsync(); Assert.Equal([1, 1], notifier.Counts); Assert.All(await Store.ListEventsAsync(calendar), e => Assert.Contains("VALARM", e.Document.Raw));
    }
    [Fact]
    public async Task StaleEditedAndDeletedEventsCannotNotifyFromAnOldSchedule()
    {
        var document = Document(); var id = await Save(document); var item = Assert.Single(await Store.ListEventsAsync(calendar)); await Repository.ScheduleAsync(item, codec.Reminders(document, clock.Now - Duration.FromDays(1), clock.Now + Duration.FromDays(7), "UTC"), clock.Now);
        var draft = codec.ReadDraft(document, "UTC"); var changed = codec.Update(document, draft with { Start = draft.Start.PlusDays(1), End = draft.End.PlusDays(1) }); await Store.SaveEventAsync(calendar, id, changed); Assert.Empty(await Repository.ClaimAsync(clock.Now)); Assert.Equal("stale", Assert.Single(await Repository.ListAsync()).State);
        await Worker().ProcessAsync(); Assert.Empty(notifier.Counts); clock.Now += Duration.FromDays(1); var claims = await Repository.ClaimAsync(clock.Now); Assert.Single(claims); await Store.DeleteEventAsync(calendar, id); Assert.Empty(await Repository.ValidateAsync(claims, CancellationToken.None)); Assert.Empty(await Repository.ListAsync());
    }
    [Fact]
    public async Task ExpiredClaimsBecomeUncertainAndDoNotRepeatAfterCrash()
    {
        var document = Document(); await Save(document); var item = Assert.Single(await Store.ListEventsAsync(calendar)); await Repository.ScheduleAsync(item, codec.Reminders(document, clock.Now - Duration.FromDays(1), clock.Now + Duration.FromDays(7), "UTC"), clock.Now); Assert.Single(await Repository.ClaimAsync(clock.Now)); clock.Now += Duration.FromMinutes(6); Assert.Empty(await Repository.ClaimAsync(clock.Now)); Assert.Equal("uncertain", Assert.Single(await Repository.ListAsync()).State); await Worker().ProcessAsync(); Assert.Empty(notifier.Counts);
    }
    [Fact]
    public async Task FailedNativeRequestsRetryAtMostThreeTimesAndUnavailableNativeDoesNotConsumeAttempts()
    {
        await Save(); notifier.Available = false; await Worker().ProcessAsync(); Assert.Empty(notifier.Counts); Assert.Equal("pending", Assert.Single(await Repository.ListAsync()).State); notifier.Available = true; notifier.Result = ReminderRequestResult.Failed;
        for (var i = 0; i < 4; i++) { await Worker().ProcessAsync(); clock.Now += Duration.FromMinutes(1); }
        Assert.Equal(3, notifier.Counts.Count); Assert.Equal("failed", Assert.Single(await Repository.ListAsync()).State);
    }
    [Fact]
    public async Task AudioAlarmsRemainInertAndLargeCalendarsAdvanceThePersistedCursor()
    {
        var raw = Document("audio").Raw.Replace("ACTION:DISPLAY", "ACTION:AUDIO", StringComparison.Ordinal); await Save(codec.Read(raw)); for (var i = 0; i < 30; i++) await Save(Document("series-" + i)); await Worker().ProcessAsync(); await Worker().ProcessAsync(); Assert.Equal(30, notifier.Counts.Sum()); Assert.Contains(await Repository.ListAsync(), r => r.State == "unsupported"); Assert.Contains("ACTION:AUDIO", (await Store.ListEventsAsync(calendar)).First().Document.Raw);
    }
    [Fact]
    public async Task GlobalReminderRetryStateDoesNotRequireAMailAccount()
    {
        var state = new DurableJobState(Get<SqliteWriteQueue>(), Get<SqliteConnectionFactory>()); await state.FailAsync(new("calendar.reminders", 0, SyncJobKind.LocalCalendarReminders), 1, 123, "Local", CancellationToken.None); Assert.Equal((1, 123L), await state.ReadAsync("calendar.reminders", CancellationToken.None));
    }
    [Fact]
    public void ReminderTimesFollowActualInstantsAcrossDstAndUnsupportedActionsAreNotEvaluated()
    {
        var document = codec.Create(new("DST", null, null, new(2026, 10, 31, 9, 0), new(2026, 10, 31, 10, 0), "America/New_York", Recurrence: "FREQ=DAILY;COUNT=3", ReminderMinutes: 1440), "dst"); var reminders = codec.Reminders(document, Instant.FromUtc(2026, 10, 29, 0, 0), Instant.FromUtc(2026, 11, 5, 0, 0), "UTC"); Assert.Equal(3, reminders.Count); Assert.All(reminders, r => Assert.Equal(Duration.FromMinutes(1440), r.Instance.Start!.Value - r.Due)); Assert.Equal(1440, codec.ReadDraft(document, "UTC").ReminderMinutes);
        var inert = codec.Read(document.Raw.Replace("ACTION:DISPLAY", "ACTION:EMAIL", StringComparison.Ordinal)); Assert.True(codec.HasUnsupportedReminders(inert)); Assert.Empty(codec.Reminders(inert, Instant.FromUtc(2026, 10, 29, 0, 0), Instant.FromUtc(2026, 11, 5, 0, 0), "UTC"));
    }
    public async Task DisposeAsync() { await services.DisposeAsync(); SqliteConnection.ClearAllPools(); foreach (var suffix in new[] { "", "-wal", "-shm" }) if (File.Exists(path + suffix)) File.Delete(path + suffix); }
    private sealed class Clock : IAppClock { public Instant Now { get; set; } = Instant.FromUtc(2026, 11, 2, 9, 45); public Instant GetCurrentInstant() => Now; }
    private sealed class Notifier : ICalendarReminderNotifier { public bool Available { get; set; } = true; public bool IsAvailable => Available; public ReminderRequestResult Result { get; set; } = ReminderRequestResult.Requested; public List<int> Counts { get; } = []; public Task<ReminderRequestResult> RequestAsync(int count, CancellationToken token = default) { Counts.Add(count); return Task.FromResult(Result); } }
}
