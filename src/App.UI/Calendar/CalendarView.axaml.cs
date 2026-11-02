using App.UI.Commands;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace App.UI.Calendar;

public partial class CalendarView : UserControl
{
    private readonly CommandRegistry commands = null!;
    private CalendarRow? clickedOccurrence;
    public CalendarView() { InitializeComponent(); IsEnabled = false; }
    public CalendarView(CalendarViewModel model, CommandRegistry commands) : this()
    {
        this.commands = commands; IsEnabled = true; DataContext = model;
        commands.Bind("calendar.previous", model.PreviousAsync); commands.Bind("calendar.next", model.NextAsync); commands.Bind("calendar.today", model.TodayAsync);
        commands.Bind("calendar.select", () => { if (model.CanEdit && clickedOccurrence is { } row && model.Items.Contains(row) && row.Event.CalendarId == model.SelectedCalendar?.Id) model.Selected = row; return Task.CompletedTask; });
        commands.Bind("calendar.refresh", model.RefreshAsync); commands.Bind("calendar.save", model.SaveAsync); commands.Bind("calendar.edit", model.EditAsync);
        commands.Bind("calendar.new", () => { model.New(); return Task.CompletedTask; }); commands.Bind("calendar.delete", () => { model.RequestDelete(); return Task.CompletedTask; });
        commands.Bind("calendar.delete.confirm", model.DeleteAsync); commands.Bind("calendar.delete.cancel", () => { model.CancelDelete(); return Task.CompletedTask; });
        AttachedToVisualTree += async (_, _) => await model.InitializeAsync();
    }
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
