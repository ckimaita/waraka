using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using App.Core.Calendar;
using App.Core.Time;
using App.UI.Localization;
using NodaTime;
using NodaTime.Text;

namespace App.UI.Calendar;

public sealed record ReminderPresentation(CalendarReminderRow Reminder)
{
    public string Summary => Reminder.Summary ?? ResourceLocalizationService.Shared.GetString("LocalCalendarUntitled");
    public string Caption => ResourceLocalizationService.Shared.Format("CalendarReminderStateAndDate", ResourceLocalizationService.Shared.GetString(Reminder.State switch { "pending" => "CalendarReminderPending", "requested" => "CalendarReminderRequested", "claimed" => "CalendarReminderProcessing", "failed" => "CalendarReminderFailed", "uncertain" => "CalendarReminderUncertain", "unsupported" => "CalendarReminderUnsupported", _ => "CalendarReminderMissed" }), App.UI.Presentation.MetadataText.Format(Reminder.Due, "mail-date"));
}

public sealed record CalendarRow(StoredCalendarEvent Event, CalendarInstance Instance, string Caption);
public sealed record CalendarDay(LocalDate Date, string Heading, string AccessibleName, double Emphasis, bool IsToday, IReadOnlyList<CalendarRow> Events) { public bool HasEvents => Events.Count > 0; }

public sealed class CalendarViewModel(ILocalCalendarStore store, ICalendarDocumentCodec codec, IAppClock clock, ICalendarReminderSettings? reminderSettings = null) : INotifyPropertyChanged
{
    private static readonly LocalDateTimePattern DateTimePattern = LocalDateTimePattern.CreateWithInvariantCulture("uuuu-MM-dd HH:mm");
    private IReadOnlyList<LocalCalendar> calendars = []; private LocalCalendar? calendar; private IReadOnlyList<CalendarRow> items = []; private CalendarRow? selected;
    private string summary = "", location = "", description = "", start = "", end = "", zone = DateTimeZoneProviders.Tzdb.GetSystemDefault().Id, recurrence = "", date = "", status = "LocalWorkspaceNotice";
    private IReadOnlyList<CalendarDay> days = []; private LocalDate? displayedAnchor; private int displayedMode; private LocalDate? displayedFirst; private LocalDate? displayedBefore; private string displayedZone = "UTC";
    private string reminderMinutes = ""; private bool unsupportedReminders;
    public string ReminderMinutesText { get => reminderMinutes; set => Set(ref reminderMinutes, value); }
    public bool CanEditReminder => !unsupportedReminders;
    private string viewerZone = DateTimeZoneProviders.Tzdb.GetSystemDefault().Id;
    public string ViewerZone { get => viewerZone; set => Set(ref viewerZone, value); }
    private string[] baseline = [];
    private string[] EditorValues => [Summary, Location, Description, Start, End, Zone, Recurrence, ReminderMinutesText, AllDay ? "1" : "0"];
    public bool IsDirty => baseline.Length > 0 && !EditorValues.SequenceEqual(baseline);
    private bool editingActive;
    public bool IsEditing => editingActive;
    private void SetEditing(bool value) { editingActive = value; Changed(nameof(IsEditing)); Changed(nameof(CanBrowse)); }
    public bool CanBrowse => !busy && !IsEditing;
    public bool IsBusy => busy;
    private TaskCompletionSource idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task WaitForIdleAsync() => busy ? idle.Task : Task.CompletedTask;
    public bool ConfirmDiscard { get; private set; }
    public void CancelEdit() { if (busy) return; if (IsDirty) { ConfirmDiscard = true; Changed(nameof(ConfirmDiscard)); } else DiscardEdit(); }
    public void KeepEditing() { ConfirmDiscard = false; Changed(nameof(ConfirmDiscard)); }
    public void DiscardEdit() { if (busy) return; KeepEditing(); NewCore(); }
    private void CaptureBaseline() { baseline = EditorValues; Changed(nameof(IsDirty)); Changed(nameof(CanBrowse)); }
    private CalendarDocument? editingDocument; private CalendarInstance? editingOccurrence;
    private bool busy, allDay, confirmDelete; private int mode; private long? editing; private string? uid;
    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<LocalCalendar> Calendars { get => calendars; private set => Set(ref calendars, value); }
    public LocalCalendar? SelectedCalendar { get => calendar; set { if (!CanBrowse) { Changed(nameof(SelectedCalendar)); return; } if (Set(ref calendar, value)) { NewCore(); } } }
    public IReadOnlyList<CalendarRow> Items { get => items; private set => Set(ref items, value); }
    public CalendarRow? Selected { get => selected; set { if (IsEditing) { Changed(nameof(Selected)); return; } if (Set(ref selected, value)) { ConfirmDelete = false; Changed(nameof(HasSelection)); Changed(nameof(SelectedCaption)); Changed(nameof(HasRecurringSelection)); KeepOccurrence(); } } }
    public bool HasSelection => Selected is not null;
    public IReadOnlyList<CalendarDay> Days { get => days; private set => Set(ref days, value); }
    public int ViewColumns => displayedMode == 0 ? 1 : 7;
    public string RangeTitle => displayedFirst is { } first && displayedBefore is { } before
        ? (displayedMode == 2 && displayedAnchor is { } anchor ? anchor.ToString("MMMM uuuu", ResourceLocalizationService.Shared.CurrentCulture) : first.ToString("D", ResourceLocalizationService.Shared.CurrentCulture) + " – " + before.PlusDays(-1).ToString("D", ResourceLocalizationService.Shared.CurrentCulture)) + " · " + displayedZone : "";
    public string SelectedCaption => Selected?.Caption ?? ResourceLocalizationService.Shared.GetString("LocalCalendarNothingSelected");
    public string Summary { get => summary; set => Set(ref summary, value); }
    public string Location { get => location; set => Set(ref location, value); }
    public string Description { get => description; set => Set(ref description, value); }
    public string Start { get => start; set => Set(ref start, value); }
    public string End { get => end; set => Set(ref end, value); }
    public string Zone { get => zone; set => Set(ref zone, value); }
    public string Recurrence { get => recurrence; set { if (Set(ref recurrence, value)) Changed(nameof(RecurrencePresetIndex)); } }
    private static readonly string[] PresetRules = ["", "FREQ=DAILY", "FREQ=WEEKLY", "FREQ=MONTHLY", "FREQ=YEARLY"];
    public int RecurrencePresetIndex { get { var index = Array.FindIndex(PresetRules, r => string.Equals(r, Recurrence, StringComparison.OrdinalIgnoreCase)); return index < 0 ? 5 : index; } set { if (value >= 0 && value < PresetRules.Length) Recurrence = PresetRules[value]; } }
    public bool CanEditRecurrence => editingOccurrence is null;
    public string Date { get => date; set => Set(ref date, value); }
    public int Mode { get => mode; set { if (Set(ref mode, value)) Changed(nameof(ViewColumns)); } }
    public bool AllDay { get => allDay; set => Set(ref allDay, value); }
    public bool CanEdit => !busy; public bool ConfirmDelete { get => confirmDelete; private set => Set(ref confirmDelete, value); }
    public void RefreshCulture()
    {
        Changed(nameof(Status)); Changed(nameof(ReminderRows)); Changed(nameof(ReminderNotice)); Changed(nameof(RangeTitle)); Changed(nameof(SelectedCaption));
        if (displayedFirst is { } first && displayedBefore is { } before)
        {
            var tz = DateTimeZoneProviders.Tzdb[displayedZone]; var previous = Selected; Items = Items.Select(row => row with { Caption = Caption(row.Instance, tz) }).ToArray();
            Selected = previous is null ? null : Items.FirstOrDefault(row => row.Event.Id == previous.Event.Id && row.Instance == previous.Instance);
            BuildDays(first, before, tz);
        }
    }
    public string Status => ResourceLocalizationService.Shared.GetString(status);
    public void New() { if (busy) return; if (IsEditing) { CancelEdit(); return; } NewCore(); SetEditing(true); }
    private void NewCore()
    {
        SetEditing(false); Zone = ViewerZone;
        editingOccurrence = null; Changed(nameof(CanEditRecurrence)); editingDocument = null; editing = null; uid = null; baseline = []; Selected = null; Summary = ""; Location = ""; Description = ""; Recurrence = ""; ReminderMinutesText = ""; unsupportedReminders = false; Changed(nameof(CanEditReminder)); AllDay = false; ConfirmDelete = false;
        var today = clock.GetCurrentInstant().InZone(DateTimeZoneProviders.Tzdb.GetZoneOrNull(ViewerZone) ?? DateTimeZone.Utc).Date;
        if (string.IsNullOrEmpty(Date)) Date = LocalDatePattern.Iso.Format(today);
        var parsed = LocalDatePattern.Iso.Parse(Date); var at = (parsed.Success ? parsed.Value : today).At(new LocalTime(9, 0)); Start = DateTimePattern.Format(at); End = DateTimePattern.Format(at.PlusHours(1)); CaptureBaseline();
    }
    public Task InitializeAsync() => IsEditing ? Task.CompletedTask : RunAsync(async () =>
    {
        Calendars = await Task.Run(() => store.ListCalendarsAsync());
        if (Calendars.Count == 0) { await Task.Run(() => store.CreateCalendarAsync(ResourceLocalizationService.Shared.GetString("LocalCalendarDefault"))); Calendars = await Task.Run(() => store.ListCalendarsAsync()); }
        calendar = Calendars.FirstOrDefault(c => c.Id == SelectedCalendar?.Id) ?? Calendars.FirstOrDefault(); Changed(nameof(SelectedCalendar)); NewCore(); await LoadCoreAsync();
    });
    public Task RefreshAsync() => IsEditing ? Task.CompletedTask : RunAsync(LoadCoreAsync);
    public Task PreviousAsync() => MoveAsync(-1);
    public Task NextAsync() => MoveAsync(1);
    public Task TodayAsync() => IsEditing ? Task.CompletedTask : RunAsync(async () =>
    {
        var tz = DateTimeZoneProviders.Tzdb.GetZoneOrNull(ViewerZone) ?? throw new ArgumentException();
        Date = LocalDatePattern.Iso.Format(clock.GetCurrentInstant().InZone(tz).Date); await LoadCoreAsync();
    });
    private Task MoveAsync(int direction) => IsEditing ? Task.CompletedTask : RunAsync(async () =>
    {
        var parsed = LocalDatePattern.Iso.Parse(Date); if (!parsed.Success) throw new ArgumentException();
        Date = LocalDatePattern.Iso.Format(Mode == 2 ? parsed.Value.PlusMonths(direction) : parsed.Value.PlusDays(direction * (Mode == 1 ? 7 : 1)));
        await LoadCoreAsync();
    });
    private static LocalDate WeekStart(LocalDate value)
    {
        var first = ResourceLocalizationService.Shared.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        var weekday = first == DayOfWeek.Sunday ? 7 : (int)first;
        return value.PlusDays(-(((int)value.DayOfWeek - weekday + 7) % 7));
    }
    private static string Caption(CalendarInstance instance, DateTimeZone tz)
    {
        var strings = ResourceLocalizationService.Shared; var culture = strings.CurrentCulture;
        var summary = instance.Summary ?? strings.GetString("LocalCalendarUntitled");
        if (instance.Start is not { } at) return strings.Format("LocalCalendarAllDayCaption", instance.StartDate?.ToString("D", culture) ?? "", summary);
        var stamp = LocalDateTimePattern.Create("g", culture).Format(at.InZone(tz).LocalDateTime);
        var caption = strings.Format("LocalCalendarTimedCaption", stamp, tz.Id, summary);
        if (instance.TimeZoneId != tz.Id && DateTimeZoneProviders.Tzdb.GetZoneOrNull(instance.TimeZoneId) is { } sourceZone)
            caption = strings.Format("LocalCalendarEventZoneCaption", caption, LocalDateTimePattern.Create("g", culture).Format(at.InZone(sourceZone).LocalDateTime), sourceZone.Id);
        return caption;
    }
    private void BuildDays(LocalDate first, LocalDate before, DateTimeZone tz)
    {
        var culture = ResourceLocalizationService.Shared.CurrentCulture;
        var selectedDate = displayedAnchor ?? first;
        var today = clock.GetCurrentInstant().InZone(tz).Date;
        var cells = new List<CalendarDay>();
        for (var day = first; day < before; day = day.PlusDays(1))
        {
            var startOfDay = tz.AtLeniently(day.At(LocalTime.Midnight)).ToInstant();
            var endOfDay = tz.AtLeniently(day.PlusDays(1).At(LocalTime.Midnight)).ToInstant();
            var matches = Items.Where(row => row.Instance.StartDate is { } startDate
                ? startDate <= day && (row.Instance.EndDate ?? startDate.PlusDays(1)) > day
                : endOfDay > startOfDay && row.Instance.Start is { } startAt && row.Instance.End is { } endAt && startAt < endOfDay && (endAt > startOfDay || endAt == startAt && startAt >= startOfDay)).ToArray();
            cells.Add(new(day, day.ToString("ddd d", culture), day.ToString("D", culture) + (day == today ? " · " + ResourceLocalizationService.Shared.GetString("LocalCalendarToday") : ""), displayedMode != 2 || day.Month == selectedDate.Month ? 1 : 0.55, day == today, matches));
        }
        Days = cells; Changed(nameof(RangeTitle)); Changed(nameof(ViewColumns));
    }
    private async Task LoadCoreAsync()
    {
        if (SelectedCalendar is not { } chosen) return;
        var parsed = LocalDatePattern.Iso.Parse(Date); var tz = DateTimeZoneProviders.Tzdb.GetZoneOrNull(ViewerZone); if (!parsed.Success || tz is null) throw new ArgumentException();
        var first = Mode switch { 1 => WeekStart(parsed.Value), 2 => WeekStart(new LocalDate(parsed.Value.Year, parsed.Value.Month, 1)), _ => parsed.Value };
        var count = Mode switch { 1 => 7, 2 => 42, _ => 1 };
        var from = first.AtStartOfDayInZone(tz).ToInstant(); var before = first.PlusDays(count).AtStartOfDayInZone(tz).ToInstant();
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
                        result.Add(new(item, instance, Caption(instance, tz)));
                    }
                }
                if (page.Count < 100) break;
            }
            return (IReadOnlyList<CalendarRow>)result.OrderBy(x => x.Instance.StartDate ?? x.Instance.Start!.Value.InZone(tz).Date).ThenBy(x => x.Instance.Start).ToArray();
        });
        displayedAnchor = parsed.Value; displayedMode = Mode; displayedFirst = first; displayedBefore = first.PlusDays(count); displayedZone = tz.Id;
        BuildDays(first, displayedBefore.Value, tz);
        Selected = null; ConfirmDelete = false; status = "LocalWorkspaceNotice"; await RefreshRemindersAsync();
    }
    public Task SaveAsync() => RunAsync(async () =>
    {
        if (!IsEditing || SelectedCalendar is not { } chosen) return;
        var a = DateTimePattern.Parse(Start); var b = DateTimePattern.Parse(End); if (!a.Success || !b.Success) throw new ArgumentException();
        int? reminder = null; if (!string.IsNullOrWhiteSpace(ReminderMinutesText)) { if (!int.TryParse(ReminderMinutesText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsedReminder) || parsedReminder is < 0 or > 10080) throw new ArgumentException(); reminder = parsedReminder; }
        var draft = new CalendarEventDraft(Summary, Location, Description, a.Value, b.Value, Zone, AllDay, string.IsNullOrWhiteSpace(Recurrence) ? null : Recurrence, ReminderMinutes: reminder);
        var original = editingDocument; var occurrence = editingOccurrence; var target = editing; var identity = uid;
        var document = await Task.Run(() => original is not null ? (occurrence is not null ? codec.UpdateOccurrence(original, occurrence, draft) : codec.Update(original, draft)) : codec.Create(draft, identity)); await Task.Run(() => store.SaveEventAsync(chosen.Id, target, document)); NewCore(); await LoadCoreAsync(); status = "LocalWorkspaceSaved";
    });
    public Task EditAsync() => RunAsync(async () =>
    {
        if (IsEditing || Selected is not { } row) return; var draft = await Task.Run(() => codec.ReadDraft(row.Event.Document, ViewerZone)); editing = row.Event.Id; uid = row.Event.Document.Uid; editingDocument = row.Event.Document; editingOccurrence = null; Changed(nameof(CanEditRecurrence));
        Summary = draft.Summary; Location = draft.Location ?? ""; Description = draft.Description ?? ""; Start = DateTimePattern.Format(draft.Start); End = DateTimePattern.Format(draft.End); Zone = draft.TimeZoneId; AllDay = draft.AllDay; Recurrence = draft.Recurrence ?? ""; ConfirmDelete = false; ReminderMinutesText = draft.ReminderMinutes?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""; unsupportedReminders = draft.HasUnsupportedReminders; Changed(nameof(CanEditReminder)); KeepOccurrence(); SetEditing(true); CaptureBaseline();
    });
    public bool HasRecurringSelection => Selected?.Instance.Recurrence is not null;
    public Task EditOccurrenceAsync() => RunAsync(async () =>
    {
        if (IsEditing || Selected is not { } row) return; var draft = await Task.Run(() => codec.ReadOccurrenceDraft(row.Event.Document, row.Instance, ViewerZone)); editing = row.Event.Id; uid = row.Event.Document.Uid; editingDocument = row.Event.Document; editingOccurrence = row.Instance; Changed(nameof(CanEditRecurrence));
        Summary = draft.Summary; Location = draft.Location ?? ""; Description = draft.Description ?? ""; Start = DateTimePattern.Format(draft.Start); End = DateTimePattern.Format(draft.End); Zone = draft.TimeZoneId; AllDay = draft.AllDay; Recurrence = ""; ConfirmDelete = false; ReminderMinutesText = draft.ReminderMinutes?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""; unsupportedReminders = draft.HasUnsupportedReminders; Changed(nameof(CanEditReminder)); KeepOccurrence(); SetEditing(true); CaptureBaseline();
    });
    public bool ConfirmCancelOccurrence { get; private set; }
    public void RequestCancelOccurrence() { if (CanBrowse && HasRecurringSelection) { ConfirmCancelOccurrence = true; Changed(nameof(ConfirmCancelOccurrence)); } }
    public void KeepOccurrence() { ConfirmCancelOccurrence = false; Changed(nameof(ConfirmCancelOccurrence)); }
    public Task CancelOccurrenceAsync() => RunAsync(async () =>
    {
        if (IsEditing || !ConfirmCancelOccurrence || Selected is not { } row || row.Instance.Recurrence is null) return; var document = await Task.Run(() => codec.UpdateOccurrence(row.Event.Document, row.Instance, null)); await Task.Run(() => store.SaveEventAsync(row.Event.CalendarId, row.Event.Id, document)); KeepOccurrence(); NewCore(); await LoadCoreAsync(); status = "LocalWorkspaceSaved";
    });
    public void RequestDelete() { if (CanBrowse) ConfirmDelete = Selected is not null; }
    public void CancelDelete() => ConfirmDelete = false;
    public Task DeleteAsync() => RunAsync(async () => { if (IsEditing || !ConfirmDelete || Selected is not { } row || row.Event.CalendarId != SelectedCalendar?.Id) return; await Task.Run(() => store.DeleteEventAsync(row.Event.CalendarId, row.Event.Id)); NewCore(); await LoadCoreAsync(); status = "LocalWorkspaceDeleted"; });
    public bool HasReminderSettings => reminderSettings is not null;
    private bool remindersEnabled; private IReadOnlyList<CalendarReminderRow> reminderRows = [];
    public bool RemindersEnabled => remindersEnabled;
    public IReadOnlyList<ReminderPresentation> ReminderRows => reminderRows.Select(r => new ReminderPresentation(r)).ToArray();
    public string ReminderNotice => ResourceLocalizationService.Shared.GetString(remindersEnabled ? "CalendarRemindersHelp" : "CalendarRemindersPaused");
    public async Task RefreshRemindersAsync()
    {
        if (reminderSettings is null) return;
        try { var result = await Task.Run(async () => (Enabled: await reminderSettings.IsEnabledAsync(), Rows: await reminderSettings.ListAsync())); remindersEnabled = result.Enabled; reminderRows = result.Rows; }
        catch { reminderRows = []; }
        foreach (var property in new[] { nameof(ReminderRows), nameof(RemindersEnabled), nameof(ReminderNotice) }) Changed(property);
    }
    public Task SetRemindersAsync(bool enabled) => RunAsync(async () => { if (reminderSettings is not null) await Task.Run(() => reminderSettings.SetEnabledAsync(enabled)); await RefreshRemindersAsync(); });
    private CalendarImportResult? importResult;
    public string TransferResult => importResult is { } result ? ResourceLocalizationService.Shared.Format("CalendarImportedCounts", result.Added, result.Skipped) : "";
    public void TransferFailed() { status = "CalendarTransferFailed"; Changed(nameof(Status)); }
    public void ReportExported() { status = "CalendarExported"; Changed(nameof(Status)); }
    public Task ImportAsync(Stream input) => IsEditing ? Task.CompletedTask : RunAsync(async () =>
    {
        if (SelectedCalendar is not { } chosen) return;
        importResult = await Task.Run(async () =>
        {
            using var buffer = new MemoryStream(); var chunk = new byte[65536]; int count; while ((count = await input.ReadAsync(chunk)) > 0) { if (buffer.Length + count > 1_048_576) throw new ArgumentException(); await buffer.WriteAsync(chunk.AsMemory(0, count)); }
            var raw = new System.Text.UTF8Encoding(false, true).GetString(buffer.ToArray()); return await store.ImportAsync(chosen.Id, codec.ReadMany(raw));
        });
        NewCore(); await LoadCoreAsync(); status = "CalendarImported"; Changed(nameof(TransferResult));
    });
    public async Task<byte[]?> ExportAsync()
    {
        if (busy || SelectedCalendar is not { } chosen) return null; busy = true; idle = new(TaskCreationOptions.RunContinuationsAsynchronously); Changed(nameof(IsBusy)); Changed(nameof(CanBrowse)); Changed(nameof(CanEdit));
        try { return await Task.Run(async () => { var events = await store.ListEventsAsync(chosen.Id, 101); var raw = codec.WriteMany(events.Select(e => e.Document).ToArray()); var bytes = new System.Text.UTF8Encoding(false, true).GetBytes(raw); if (bytes.Length > 1_048_576) throw new ArgumentException(); return bytes; }); }
        catch { TransferFailed(); return null; }
        finally { busy = false; idle.TrySetResult(); Changed(nameof(IsBusy)); Changed(nameof(CanBrowse)); Changed(nameof(CanEdit)); }
    }
    private async Task RunAsync(Func<Task> action)
    {
        if (busy) return; busy = true; idle = new(TaskCreationOptions.RunContinuationsAsynchronously); Changed(nameof(IsBusy)); Changed(nameof(CanBrowse)); Changed(nameof(CanEdit));
        try { await action(); }
        catch (ArgumentException e) { status = e.Message == "CalendarExceptionEditUnsupported" ? "CalendarExceptionEditUnsupported" : e.Message == "CalendarUnsupportedInput" ? "CalendarUnsupportedInput" : "LocalCalendarInvalid"; }
        catch { status = "StatusError"; }
        finally { busy = false; idle.TrySetResult(); Changed(nameof(IsBusy)); Changed(nameof(CanBrowse)); Changed(nameof(CanEdit)); Changed(nameof(Status)); }
    }
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null) { if (EqualityComparer<T>.Default.Equals(field, value)) return false; field = value; Changed(name); if (name is not (nameof(IsDirty) or nameof(CanBrowse))) { Changed(nameof(IsDirty)); Changed(nameof(CanBrowse)); } return true; }
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}
