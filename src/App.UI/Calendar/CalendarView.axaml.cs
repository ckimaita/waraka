using App.UI.Commands;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using App.UI.Localization;

namespace App.UI.Calendar;

public partial class CalendarView : UserControl
{
    private readonly CommandRegistry commands = null!;
    private CalendarRow? clickedOccurrence; private bool choosing;
    public CalendarView() { InitializeComponent(); IsEnabled = false; }
    public CalendarView(CalendarViewModel model, CommandRegistry commands) : this()
    {
        this.commands = commands; commands.Bind("calendar.reminders.pause", () => model.SetRemindersAsync(false)); commands.Bind("calendar.reminders.enable", () => model.SetRemindersAsync(true)); commands.Bind("calendar.import", ImportAsync); commands.Bind("calendar.export", ExportAsync); IsEnabled = true; DataContext = model;
        commands.Bind("calendar.previous", model.PreviousAsync); commands.Bind("calendar.next", model.NextAsync); commands.Bind("calendar.today", model.TodayAsync);
        commands.Bind("calendar.select", () => { if (model.CanBrowse && clickedOccurrence is { } row && model.Items.Contains(row) && row.Event.CalendarId == model.SelectedCalendar?.Id) model.Selected = row; return Task.CompletedTask; });
        commands.Bind("calendar.occurrence.edit", async () => { await model.EditOccurrenceAsync(); FocusEditor(); }); commands.Bind("calendar.occurrence.cancel", () => { model.RequestCancelOccurrence(); return Task.CompletedTask; }); commands.Bind("calendar.occurrence.confirm", model.CancelOccurrenceAsync); commands.Bind("calendar.occurrence.keep", () => { model.KeepOccurrence(); return Task.CompletedTask; });
        commands.Bind("calendar.edit.cancel", () => { model.CancelEdit(); return Task.CompletedTask; }); commands.Bind("calendar.edit.discard", () => { model.DiscardEdit(); return Task.CompletedTask; }); commands.Bind("calendar.edit.keep", () => { model.KeepEditing(); return Task.CompletedTask; });
        commands.Bind("calendar.refresh", model.RefreshAsync); commands.Bind("calendar.save", model.SaveAsync); commands.Bind("calendar.edit", async () => { await model.EditAsync(); FocusEditor(); });
        commands.Bind("calendar.new", () => { model.New(); FocusEditor(); return Task.CompletedTask; }); commands.Bind("calendar.delete", () => { model.RequestDelete(); return Task.CompletedTask; });
        commands.Bind("calendar.delete.confirm", model.DeleteAsync); commands.Bind("calendar.delete.cancel", () => { model.CancelDelete(); return Task.CompletedTask; });
        AttachedToVisualTree += async (_, _) => await model.InitializeAsync();
    }
    private void FocusEditor() { if (DataContext is CalendarViewModel { IsEditing: true }) this.FindControl<TextBox>("CalendarSummary")?.Focus(); }
    private FilePickerFileType IcsType => new(ResourceLocalizationService.Shared.GetString("CalendarIcsFormat")) { Patterns = ["*.ics"], MimeTypes = ["text/calendar"] };
    private async Task ImportAsync()
    {
        if (choosing || DataContext is not CalendarViewModel { CanEdit: true } model || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return; choosing = true;
        try { var files = await storage.OpenFilePickerAsync(new() { Title = ResourceLocalizationService.Shared.GetString("CalendarImport"), AllowMultiple = false, FileTypeFilter = [IcsType] }); if (files.Count != 1) return; await using var input = await files[0].OpenReadAsync(); await model.ImportAsync(input); } catch { model.TransferFailed(); } finally { choosing = false; }
    }
    private async Task ExportAsync()
    {
        if (choosing || DataContext is not CalendarViewModel { CanEdit: true } model || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return; choosing = true;
        try { var bytes = await model.ExportAsync(); if (bytes is null) return; var file = await storage.SaveFilePickerAsync(new() { Title = ResourceLocalizationService.Shared.GetString("CalendarExport"), DefaultExtension = "ics", FileTypeChoices = [IcsType] }); if (file is null) return; await using var output = await file.OpenWriteAsync(); await Task.Run(async () => { if (output.CanSeek) output.SetLength(0); await output.WriteAsync(bytes); await output.FlushAsync(); }); model.ReportExported(); } catch { model.TransferFailed(); } finally { choosing = false; }
    }
    private async void OnPauseReminders(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.reminders.pause");
    private async void OnEnableReminders(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.reminders.enable");
    private async void OnCancelEdit(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.edit.cancel");
    private async void OnDiscardEdit(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.edit.discard");
    private async void OnKeepEditing(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.edit.keep");
    private async void OnImport(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.import");
    private async void OnExport(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.export");
    private async void OnEditOccurrence(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.occurrence.edit");
    private async void OnCancelOccurrence(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.occurrence.cancel");
    private async void OnConfirmOccurrence(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.occurrence.confirm");
    private async void OnKeepOccurrence(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.occurrence.keep");
    private async void OnSelectOccurrence(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: CalendarRow row }) { clickedOccurrence = row; await commands.ExecuteAsync("calendar.select"); clickedOccurrence = null; }
    }
    private async void OnPrevious(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.previous");
    private async void OnNext(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.next");
    private async void OnToday(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.today");
    private async void OnRangeChanged(object? sender, SelectionChangedEventArgs e) { if (DataContext is CalendarViewModel { CanEdit: true } && commands is not null) await commands.ExecuteAsync("calendar.refresh"); }
    private async void OnRefresh(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.refresh");
    private async void OnSave(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.save");
    private async void OnEdit(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.edit");
    private async void OnNew(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.new");
    private async void OnDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.delete");
    private async void OnConfirmDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.delete.confirm");
    private async void OnCancelDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.delete.cancel");
}
