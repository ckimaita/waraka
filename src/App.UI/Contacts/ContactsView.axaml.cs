using App.UI.Commands;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace App.UI.Contacts;

public partial class ContactsView : UserControl
{
    private readonly CommandRegistry commands = null!;
    public ContactsView() { InitializeComponent(); IsEnabled = false; }
    public ContactsView(ContactsViewModel model, CommandRegistry commands) : this()
    {
        this.commands = commands; IsEnabled = true; DataContext = model;
        commands.Bind("contacts.search", model.RefreshAsync); commands.Bind("contacts.save", model.SaveAsync);
        commands.Bind("contacts.new", () => { model.New(); return Task.CompletedTask; });
        commands.Bind("contacts.delete", () => { model.RequestDelete(); return Task.CompletedTask; });
        commands.Bind("contacts.delete.confirm", model.DeleteAsync);
        commands.Bind("contacts.delete.cancel", () => { model.CancelDelete(); return Task.CompletedTask; });
        AttachedToVisualTree += async (_, _) => await model.RefreshAsync();
    }
    private async void OnSearch(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.search");
    private async void OnNew(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.new");
    private async void OnSave(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.save");
    private async void OnDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.delete");
    private async void OnConfirmDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.delete.confirm");
    private async void OnCancelDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.delete.cancel");
}
