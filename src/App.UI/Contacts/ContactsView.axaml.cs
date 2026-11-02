using App.UI.Commands;
using App.UI.Localization;
using Avalonia.Platform.Storage;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace App.UI.Contacts;

public partial class ContactsView : UserControl
{
    private readonly CommandRegistry commands = null!;
    private bool choosing;
    public ContactsView() { InitializeComponent(); IsEnabled = false; }
    public ContactsView(ContactsViewModel model, CommandRegistry commands) : this()
    {
        this.commands = commands; IsEnabled = true; DataContext = model;
        commands.Bind("contacts.import", ImportAsync); commands.Bind("contacts.export", ExportAsync);
        commands.Bind("contacts.search", model.RefreshAsync); commands.Bind("contacts.save", model.SaveAsync);
        commands.Bind("contacts.new", () => { model.New(); return Task.CompletedTask; });
        commands.Bind("contacts.delete", () => { model.RequestDelete(); return Task.CompletedTask; });
        commands.Bind("contacts.delete.confirm", model.DeleteAsync);
        commands.Bind("contacts.delete.cancel", () => { model.CancelDelete(); return Task.CompletedTask; });
        AttachedToVisualTree += async (_, _) => await model.RefreshAsync();
    }
    private FilePickerFileType VCardType => new(ResourceLocalizationService.Shared.GetString("ContactsVCardFormat")) { Patterns = ["*.vcf"], MimeTypes = ["text/vcard", "text/x-vcard"] };
    private async Task ImportAsync()
    {
        if (choosing || DataContext is not ContactsViewModel { CanEdit: true } model || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        choosing = true;
        try
        {
            var files = await storage.OpenFilePickerAsync(new() { Title = ResourceLocalizationService.Shared.GetString("ContactsImport"), AllowMultiple = false, FileTypeFilter = [VCardType] });
            if (files.Count != 1) return; await using var input = await files[0].OpenReadAsync(); await model.ImportAsync(input);
        }
        catch { model.TransferFailed(); }
        finally { choosing = false; }
    }
    private async Task ExportAsync()
    {
        if (choosing || DataContext is not ContactsViewModel { CanEdit: true } model || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        choosing = true;
        try
        {
            var content = await model.ExportAsync(); if (content is null) return;
            var file = await storage.SaveFilePickerAsync(new() { Title = ResourceLocalizationService.Shared.GetString("ContactsExport"), DefaultExtension = "vcf", FileTypeChoices = [VCardType] });
            if (file is null) return; await using var output = await file.OpenWriteAsync(); await Task.Run(async () => { if (output.CanSeek) output.SetLength(0); await output.WriteAsync(content); await output.FlushAsync(); }); model.ReportExported();
        }
        catch { model.TransferFailed(); }
        finally { choosing = false; }
    }
    private async void OnImport(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.import");
    private async void OnExport(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.export");
    private async void OnSearch(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.search");
    private async void OnNew(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.new");
    private async void OnSave(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.save");
    private async void OnDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.delete");
    private async void OnConfirmDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.delete.confirm");
    private async void OnCancelDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.delete.cancel");
}
