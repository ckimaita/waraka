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
        var store = new Store(); var model = new CalendarViewModel(store, new CalendarDocumentCodec(), new Clock()) { Zone = "Africa/Nairobi", ViewerZone = "Africa/Nairobi" };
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
    [Fact]
    public async Task MonthGridHonorsCultureAndIncludesAdjacentDaysAndNavigation()
    {
        var strings = App.UI.Localization.ResourceLocalizationService.Shared; var previous = strings.CurrentCulture;
        try
        {
            strings.SetCulture(System.Globalization.CultureInfo.GetCultureInfo("en-GB"));
            var model = new CalendarViewModel(new Store(), new CalendarDocumentCodec(), new Clock()) { Zone = "UTC", ViewerZone = "UTC" }; await model.InitializeAsync(); model.Mode = 2; model.Date = "2026-11-02"; await model.RefreshAsync();
            Assert.Equal(42, model.Days.Count); Assert.Equal(new LocalDate(2026, 10, 26), model.Days[0].Date); Assert.Equal(IsoDayOfWeek.Monday, model.Days[0].Date.DayOfWeek); Assert.Equal(0.55, model.Days[0].Emphasis); Assert.Single(model.Days.Where(x => x.IsToday));
            await model.NextAsync(); Assert.StartsWith("2026-12", model.Date); await model.PreviousAsync(); Assert.StartsWith("2026-11", model.Date);
            model.Mode = 1; await model.RefreshAsync(); Assert.Equal(7, model.Days.Count); await model.NextAsync(); Assert.Equal("2026-11-09", model.Date); await model.TodayAsync(); Assert.Equal("2026-11-02", model.Date);
        }
        finally { strings.SetCulture(previous); }
    }
    [Fact]
    public async Task MidnightEndIsExclusiveAndChangingSelectionCancelsPendingDeletion()
    {
        var model = new CalendarViewModel(new Store(), new CalendarDocumentCodec(), new Clock()) { Zone = "UTC", ViewerZone = "UTC" }; await model.InitializeAsync(); model.Mode = 1; model.Date = "2026-11-02"; model.New(); model.Summary = "Overnight"; model.Start = "2026-11-02 23:00"; model.End = "2026-11-04 00:00"; await model.SaveAsync();
        Assert.Single(model.Days.Single(d => d.Date == new LocalDate(2026, 11, 2)).Events); Assert.Single(model.Days.Single(d => d.Date == new LocalDate(2026, 11, 3)).Events); Assert.Empty(model.Days.Single(d => d.Date == new LocalDate(2026, 11, 4)).Events);
        model.Selected = Assert.Single(model.Items); model.RequestDelete(); Assert.True(model.ConfirmDelete); model.Selected = null; Assert.False(model.ConfirmDelete);
    }
    [Fact]
    public async Task IncompleteDateInputDoesNotBreakCultureRefreshOrReplaceTheDisplayedGrid()
    {
        var model = new CalendarViewModel(new Store(), new CalendarDocumentCodec(), new Clock()) { Zone = "UTC", ViewerZone = "UTC" }; await model.InitializeAsync(); model.Mode = 2; await model.RefreshAsync();
        Assert.Equal(42, model.Days.Count); model.Date = "2026-"; model.Mode = 0; await model.RefreshAsync(); model.RefreshCulture();
        Assert.Equal(42, model.Days.Count); Assert.Equal(7, model.ViewColumns); Assert.True(model.CanEdit);
    }
    [Fact]
    public async Task ExplicitEditingKeepsSelectionAndDirtyFieldsUntilSaveOrDiscard()
    {
        var model = new CalendarViewModel(new Store(), new CalendarDocumentCodec(), new Clock()) { Zone = "UTC", ViewerZone = "UTC" }; await model.InitializeAsync(); Assert.False(model.IsEditing); model.New(); Assert.True(model.IsEditing); model.Summary = "Do not lose"; var start = model.Start;
        await model.RefreshAsync(); await model.InitializeAsync(); model.New(); Assert.Equal("Do not lose", model.Summary); Assert.Equal(start, model.Start); Assert.True(model.ConfirmDiscard); Assert.False(model.CanBrowse); model.KeepEditing(); Assert.True(model.IsDirty); model.DiscardEdit(); Assert.False(model.IsEditing); Assert.False(model.IsDirty); Assert.True(model.CanBrowse);
    }
    [Fact]
    public async Task OccurrenceEditorUpdatesOnlyTheCapturedInstanceAndRequiresCancelConfirmation()
    {
        var store = new Store(); var model = new CalendarViewModel(store, new CalendarDocumentCodec(), new Clock()) { Zone = "UTC", ViewerZone = "UTC" }; await model.InitializeAsync(); model.New(); model.Summary = "Series"; model.Recurrence = "FREQ=DAILY;COUNT=3"; model.Mode = 1; model.Date = "2026-11-02"; await model.SaveAsync(); model.Selected = model.Items[1]; var target = model.Selected; await model.EditOccurrenceAsync(); Assert.False(model.CanEditRecurrence); model.Selected = model.Items[0]; Assert.Equal(target, model.Selected); model.Summary = "Changed"; await model.SaveAsync(); Assert.Equal(3, model.Items.Count); Assert.Single(model.Items.Where(r => r.Instance.Summary == "Changed"));
        model.Selected = model.Items.Single(r => r.Instance.Summary == "Changed"); await model.CancelOccurrenceAsync(); Assert.Equal(3, model.Items.Count); model.RequestCancelOccurrence(); await model.CancelOccurrenceAsync(); Assert.Equal(2, model.Items.Count); Assert.Single(store.Events);
    }
    [Fact]
    public async Task ReminderSettingsDoNotChangeTheDirtyAppointmentAndSupportedAlarmsRoundTrip()
    {
        var store = new Store(); var settings = new ReminderSettings(); var model = new CalendarViewModel(store, new CalendarDocumentCodec(), new Clock(), settings) { Zone = "UTC", ViewerZone = "UTC" }; await model.InitializeAsync(); Assert.True(model.RemindersEnabled); model.New(); model.Summary = "Reminder"; model.ReminderMinutesText = "15"; await model.SaveAsync(); Assert.Contains("VALARM", Assert.Single(store.Events).Document.Raw); model.Selected = Assert.Single(model.Items); await model.EditAsync(); Assert.Equal("15", model.ReminderMinutesText); model.ReminderMinutesText = "10"; await model.SetRemindersAsync(false); Assert.False(model.RemindersEnabled); Assert.True(model.IsDirty); Assert.Equal("10", model.ReminderMinutesText); model.CancelEdit(); Assert.True(model.ConfirmDiscard); model.DiscardEdit(); Assert.False(model.IsDirty);
    }
    private sealed class ReminderSettings : ICalendarReminderSettings
    {
        private bool enabled = true; public Task<bool> IsEnabledAsync(CancellationToken token = default) => Task.FromResult(enabled); public Task SetEnabledAsync(bool value, CancellationToken token = default) { enabled = value; return Task.CompletedTask; }
        public Task<IReadOnlyList<CalendarReminderRow>> ListAsync(CancellationToken token = default) => Task.FromResult<IReadOnlyList<CalendarReminderRow>>([]);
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
