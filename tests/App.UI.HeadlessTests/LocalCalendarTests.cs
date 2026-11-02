using App.Core.Calendar;
using App.Core.Time;
using App.Calendar;
using App.UI.Calendar;
using NodaTime;

namespace App.UI.HeadlessTests;

public sealed class LocalCalendarTests
{
    [Fact]
    public async Task AppointmentWorkflowPreservesZoneAndEditsWholeSeriesBeforeConfirmedDeletion()
    {
        var store = new Store(); var model = new CalendarViewModel(store, new CalendarDocumentCodec(), new Clock()) { Zone = "Africa/Nairobi" };
        await model.InitializeAsync(); Assert.Single(model.Calendars); model.Date = "2026-11-02"; model.Mode = 1; model.New(); model.Summary = "Appointment"; model.Recurrence = "FREQ=DAILY;COUNT=3";
        await model.SaveAsync(); Assert.Equal(3, model.Items.Count); Assert.Single(store.Events); Assert.All(model.Items, row => Assert.Equal(6, row.Instance.Start!.Value.InUtc().Hour));
        model.Selected = model.Items[1]; await model.EditAsync(); Assert.Equal("2026-11-02 09:00", model.Start); model.Summary = "Changed"; await model.SaveAsync(); Assert.Single(store.Events); Assert.All(model.Items, row => Assert.Equal("Changed", row.Instance.Summary));
        model.Selected = model.Items[0]; await model.DeleteAsync(); Assert.Single(store.Events); model.RequestDelete(); await model.DeleteAsync(); Assert.Empty(store.Events); Assert.Empty(model.Items);
    }
    [Fact]
    public async Task InvalidDateOrZoneDoesNotPersistAnEvent()
    {
        var store = new Store(); var model = new CalendarViewModel(store, new CalendarDocumentCodec(), new Clock()); await model.InitializeAsync(); model.Summary = "Invalid"; model.Zone = "Not/AZone"; await model.SaveAsync(); Assert.Empty(store.Events); Assert.True(model.CanEdit);
        model.Zone = "UTC"; model.Start = "not a date"; await model.SaveAsync(); Assert.Empty(store.Events);
    }
    private sealed class Clock : IAppClock { public Instant GetCurrentInstant() => Instant.FromUtc(2026, 11, 2, 0, 0); }
    private sealed class Store : ILocalCalendarStore
    {
        private readonly List<LocalCalendar> calendars = []; public List<StoredCalendarEvent> Events { get; } = [];
        public Task<IReadOnlyList<LocalCalendar>> ListCalendarsAsync(CancellationToken token = default) => Task.FromResult<IReadOnlyList<LocalCalendar>>(calendars.ToArray());
        public Task<long> CreateCalendarAsync(string name, string? color = null, CancellationToken token = default) { calendars.Add(new(1, name, color)); return Task.FromResult(1L); }
        public Task<IReadOnlyList<StoredCalendarEvent>> ListEventsAsync(long calendarId, int limit = 500, int offset = 0, CancellationToken token = default) => Task.FromResult<IReadOnlyList<StoredCalendarEvent>>(Events.Where(x => x.CalendarId == calendarId).Skip(offset).Take(limit).ToArray());
        public Task<long> SaveEventAsync(long calendarId, long? eventId, CalendarDocument doc, CancellationToken token = default) { var id = eventId ?? 1; Events.RemoveAll(x => x.Id == id); Events.Add(new(id, calendarId, doc)); return Task.FromResult(id); }
        public Task DeleteEventAsync(long calendarId, long eventId, CancellationToken token = default) { Events.RemoveAll(x => x.CalendarId == calendarId && x.Id == eventId); return Task.CompletedTask; }
    }
}
