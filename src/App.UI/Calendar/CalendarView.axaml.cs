using App.UI.Commands;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace App.UI.Calendar;

public partial class CalendarView : UserControl
{
    private readonly CommandRegistry commands = null!;
    public CalendarView() { InitializeComponent(); IsEnabled = false; }
    public CalendarView(CalendarViewModel model, CommandRegistry commands) : this()
    {
        this.commands = commands; IsEnabled = true; DataContext = model;
        commands.Bind("calendar.refresh", model.RefreshAsync); commands.Bind("calendar.save", model.SaveAsync); commands.Bind("calendar.edit", model.EditAsync);
        commands.Bind("calendar.new", () => { model.New(); return Task.CompletedTask; }); commands.Bind("calendar.delete", () => { model.RequestDelete(); return Task.CompletedTask; });
        commands.Bind("calendar.delete.confirm", model.DeleteAsync); commands.Bind("calendar.delete.cancel", () => { model.CancelDelete(); return Task.CompletedTask; });
        AttachedToVisualTree += async (_, _) => await model.InitializeAsync();
    }
    private async void OnRefresh(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.refresh");
    private async void OnSave(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.save");
    private async void OnEdit(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.edit");
    private async void OnNew(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.new");
    private async void OnDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.delete");
    private async void OnConfirmDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.delete.confirm");
    private async void OnCancelDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("calendar.delete.cancel");
}
