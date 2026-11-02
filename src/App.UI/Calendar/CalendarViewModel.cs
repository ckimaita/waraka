using System.ComponentModel;
using System.Runtime.CompilerServices;
using App.Core.Calendar;
using App.Core.Time;
using App.UI.Localization;
using NodaTime;
using NodaTime.Text;

namespace App.UI.Calendar;

public sealed record CalendarRow(StoredCalendarEvent Event, CalendarInstance Instance, string Caption);
public sealed class CalendarViewModel(ILocalCalendarStore store, ICalendarDocumentCodec codec, IAppClock clock) : INotifyPropertyChanged
{
    private static readonly LocalDateTimePattern DateTimePattern = LocalDateTimePattern.CreateWithInvariantCulture("uuuu-MM-dd HH:mm");
    private IReadOnlyList<LocalCalendar> calendars = []; private LocalCalendar? calendar; private IReadOnlyList<CalendarRow> items = []; private CalendarRow? selected;
    private string summary = "", location = "", description = "", start = "", end = "", zone = DateTimeZoneProviders.Tzdb.GetSystemDefault().Id, recurrence = "", date = "", status = "LocalWorkspaceNotice";
    private bool busy, allDay, confirmDelete; private int mode; private long? editing; private string? uid;
    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<LocalCalendar> Calendars { get => calendars; private set => Set(ref calendars, value); }
    public LocalCalendar? SelectedCalendar { get => calendar; set { if (Set(ref calendar, value)) { New(); } } }
    public IReadOnlyList<CalendarRow> Items { get => items; private set => Set(ref items, value); }
    public CalendarRow? Selected { get => selected; set => Set(ref selected, value); }
    public string Summary { get => summary; set => Set(ref summary, value); }
    public string Location { get => location; set => Set(ref location, value); }
    public string Description { get => description; set => Set(ref description, value); }
    public string Start { get => start; set => Set(ref start, value); }
    public string End { get => end; set => Set(ref end, value); }
    public string Zone { get => zone; set => Set(ref zone, value); }
    public string Recurrence { get => recurrence; set => Set(ref recurrence, value); }
    public string Date { get => date; set => Set(ref date, value); }
    public int Mode { get => mode; set => Set(ref mode, value); }
    public bool AllDay { get => allDay; set => Set(ref allDay, value); }
    public bool CanEdit => !busy; public bool ConfirmDelete { get => confirmDelete; private set => Set(ref confirmDelete, value); }
    public void RefreshCulture() => Changed(nameof(Status));
    public string Status => ResourceLocalizationService.Shared.GetString(status);
    public void New()
    {
        editing = null; uid = null; Selected = null; Summary = ""; Location = ""; Description = ""; Recurrence = ""; AllDay = false; ConfirmDelete = false;
        var today = clock.GetCurrentInstant().InZone(DateTimeZoneProviders.Tzdb.GetZoneOrNull(Zone) ?? DateTimeZone.Utc).Date;
        if (string.IsNullOrEmpty(Date)) Date = LocalDatePattern.Iso.Format(today);
        var parsed = LocalDatePattern.Iso.Parse(Date); var at = (parsed.Success ? parsed.Value : today).At(new LocalTime(9, 0)); Start = DateTimePattern.Format(at); End = DateTimePattern.Format(at.PlusHours(1));
    }
    public Task InitializeAsync() => RunAsync(async () =>
    {
        Calendars = await Task.Run(() => store.ListCalendarsAsync());
        if (Calendars.Count == 0) { await Task.Run(() => store.CreateCalendarAsync(ResourceLocalizationService.Shared.GetString("LocalCalendarDefault"))); Calendars = await Task.Run(() => store.ListCalendarsAsync()); }
        SelectedCalendar = Calendars.FirstOrDefault(c => c.Id == SelectedCalendar?.Id) ?? Calendars.FirstOrDefault(); await LoadCoreAsync();
    });
    public Task RefreshAsync() => RunAsync(LoadCoreAsync);
    private async Task LoadCoreAsync()
    {
        if (SelectedCalendar is not { } chosen) return;
        var parsed = LocalDatePattern.Iso.Parse(Date); var tz = DateTimeZoneProviders.Tzdb.GetZoneOrNull(Zone); if (!parsed.Success || tz is null) throw new ArgumentException();
        var first = parsed.Value; var days = Mode switch { 1 => 7, 2 => CalendarSystem.Iso.GetDaysInMonth(first.Year, first.Month), _ => 1 }; if (Mode == 2) first = new(first.Year, first.Month, 1);
        var from = first.AtStartOfDayInZone(tz).ToInstant(); var before = first.PlusDays(days).AtStartOfDayInZone(tz).ToInstant();
        Items = await Task.Run(async () =>
        {
            var result = new List<CalendarRow>(); var characters = 0; var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var offset = 0; ; offset += 100)
            {
                var page = await store.ListEventsAsync(chosen.Id, 100, offset);
                foreach (var item in page)
                {
                    characters += item.Document.Raw.Length; if (characters > 8_388_608 || watch.Elapsed > TimeSpan.FromSeconds(8)) throw new ArgumentException();
                    foreach (var instance in codec.Expand(item.Document, from, before, tz.Id))
                    {
                        if (result.Count >= 1000) throw new ArgumentException();
                        var stamp = instance.Start is { } instant ? instant.InZone(tz).ToString("uuuu-MM-dd HH:mm", null) : instance.StartDate?.ToString("uuuu-MM-dd", null);
                        result.Add(new(item, instance, stamp + "  " + instance.Summary));
                    }
                }
                if (page.Count < 100) break;
            }
            return (IReadOnlyList<CalendarRow>)result.OrderBy(x => x.Instance.StartDate ?? x.Instance.Start!.Value.InZone(tz).Date).ThenBy(x => x.Instance.Start).ToArray();
        });
        Selected = null; ConfirmDelete = false; status = "LocalWorkspaceNotice";
    }
    public Task SaveAsync() => RunAsync(async () =>
    {
        if (SelectedCalendar is not { } chosen) return;
        var a = DateTimePattern.Parse(Start); var b = DateTimePattern.Parse(End); if (!a.Success || !b.Success) throw new ArgumentException();
        var draft = new CalendarEventDraft(Summary, Location, Description, a.Value, b.Value, Zone, AllDay, string.IsNullOrWhiteSpace(Recurrence) ? null : Recurrence);
        var document = await Task.Run(() => codec.Create(draft, uid)); await Task.Run(() => store.SaveEventAsync(chosen.Id, editing, document)); New(); await LoadCoreAsync(); status = "LocalWorkspaceSaved";
    });
    public Task EditAsync() => RunAsync(async () =>
    {
        if (Selected is not { } row) return; var draft = await Task.Run(() => codec.ReadDraft(row.Event.Document, Zone)); editing = row.Event.Id; uid = row.Event.Document.Uid;
        Summary = draft.Summary; Location = draft.Location ?? ""; Description = draft.Description ?? ""; Start = DateTimePattern.Format(draft.Start); End = DateTimePattern.Format(draft.End); Zone = draft.TimeZoneId; AllDay = draft.AllDay; Recurrence = draft.Recurrence ?? ""; ConfirmDelete = false;
    });
    public void RequestDelete() => ConfirmDelete = Selected is not null;
    public void CancelDelete() => ConfirmDelete = false;
    public Task DeleteAsync() => RunAsync(async () => { if (!ConfirmDelete || Selected is not { } row) return; await Task.Run(() => store.DeleteEventAsync(row.Event.CalendarId, row.Event.Id)); New(); await LoadCoreAsync(); status = "LocalWorkspaceDeleted"; });
    private async Task RunAsync(Func<Task> action)
    {
        if (busy) return; busy = true; Changed(nameof(CanEdit));
        try { await action(); }
        catch (ArgumentException) { status = "LocalCalendarInvalid"; }
        catch { status = "StatusError"; }
        finally { busy = false; Changed(nameof(CanEdit)); Changed(nameof(Status)); }
    }
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null) { if (EqualityComparer<T>.Default.Equals(field, value)) return false; field = value; Changed(name); return true; }
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}
