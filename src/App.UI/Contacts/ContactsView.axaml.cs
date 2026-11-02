using App.UI.Commands;
using App.UI.Localization;
using Avalonia.Platform.Storage;
using Avalonia.Input.Platform;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace App.UI.Contacts;

public partial class ContactsView : UserControl
{
    private readonly CommandRegistry commands = null!;
    private bool choosing;
    private App.Core.Contacts.ContactMessage? pendingMessage; private App.Core.Mail.AttachmentOccurrence? pendingFile;
    private ContactField? pendingField; private string? pendingAddress;
    public ContactsView() { InitializeComponent(); IsEnabled = false; }
    public ContactsView(ContactsViewModel model, CommandRegistry commands) : this()
    {
        this.commands = commands; IsEnabled = true; DataContext = model;
        commands.Bind("contacts.activity.message", () => model.OpenMessageAsync(pendingMessage)); commands.Bind("contacts.activity.file", () => model.OpenFileMessageAsync(pendingFile)); commands.Bind("contacts.activity.files", model.ViewFilesAsync);
        commands.Bind("contacts.capture.pause", () => model.SetCaptureEnabledAsync(false)); commands.Bind("contacts.capture.enable", () => model.SetCaptureEnabledAsync(true)); commands.Bind("contacts.capture.rules", model.SaveCaptureRulesAsync);
        commands.Bind("contacts.import", ImportAsync); commands.Bind("contacts.export", ExportAsync);
        commands.Bind("contacts.search", model.RefreshAsync); commands.Bind("contacts.save", model.SaveAsync);
        commands.Bind("contacts.edit", () => { model.Edit(); if (model.IsEditing) this.FindControl<TextBox>("ContactName")?.Focus(); return Task.CompletedTask; });
        commands.Bind("contacts.edit.cancel", () => { model.CancelEdit(); return Task.CompletedTask; });
        commands.Bind("contacts.edit.discard", () => { model.DiscardEdit(); return Task.CompletedTask; });
        commands.Bind("contacts.edit.keep", () => { model.KeepEditing(); return Task.CompletedTask; });
        commands.Bind("contacts.email.add", () => { model.AddEmail(); return Task.CompletedTask; });
        commands.Bind("contacts.phone.add", () => { model.AddPhone(); return Task.CompletedTask; });
        commands.Bind("contacts.email.remove", () => { if (pendingField is { } field) model.RemoveEmail(field); return Task.CompletedTask; });
        commands.Bind("contacts.phone.remove", () => { if (pendingField is { } field) model.RemovePhone(field); return Task.CompletedTask; });
        commands.Bind("contacts.email.send", () => model.SendEmailAsync(pendingAddress));
        commands.Bind("contacts.email.copy", () => CopyAsync(true)); commands.Bind("contacts.phone.copy", () => CopyAsync(false));
        commands.Bind("contacts.new", () => { model.New(); if (model.IsEditing) this.FindControl<TextBox>("ContactName")?.Focus(); return Task.CompletedTask; });
        commands.Bind("contacts.delete", () => { model.RequestDelete(); return Task.CompletedTask; });
        commands.Bind("contacts.delete.confirm", model.DeleteAsync);
        commands.Bind("contacts.delete.cancel", () => { model.CancelDelete(); return Task.CompletedTask; });
        AttachedToVisualTree += async (_, _) => await model.RefreshAsync();
    }
    private FilePickerFileType VCardType => new(ResourceLocalizationService.Shared.GetString("ContactsVCardFormat")) { Patterns = ["*.vcf"], MimeTypes = ["text/vcard", "text/x-vcard"] };
    private async Task ImportAsync()
    {
        if (choosing || DataContext is not ContactsViewModel { CanBrowse: true } model || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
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
        if (choosing || DataContext is not ContactsViewModel { CanBrowse: true } model || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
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
    private async Task CopyAsync(bool email)
    {
        if (DataContext is not ContactsViewModel { CanBrowse: true, Selected: { } selected } model || pendingAddress is not { } address) return;
        if (!(email ? selected.Emails : selected.Phones).Contains(address, StringComparer.Ordinal)) return;
        try { if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) await clipboard.SetTextAsync(address); else model.ActionUnavailable(); }
        catch { model.ActionUnavailable(); }
    }
    private async void OnActivityMessage(object? sender, RoutedEventArgs e) { pendingMessage = (sender as Button)?.Tag as App.Core.Contacts.ContactMessage; try { await commands.ExecuteAsync("contacts.activity.message"); } finally { pendingMessage = null; } }
    private async void OnActivityFile(object? sender, RoutedEventArgs e) { pendingFile = (sender as Button)?.Tag as App.Core.Mail.AttachmentOccurrence; try { await commands.ExecuteAsync("contacts.activity.file"); } finally { pendingFile = null; } }
    private async void OnViewFiles(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.activity.files");
    private async void OnOriginChanged(object? sender, SelectionChangedEventArgs e) { if (commands is not null && DataContext is ContactsViewModel { CanBrowse: true }) await commands.ExecuteAsync("contacts.search"); }
    private async void OnPauseCapture(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.capture.pause");
    private async void OnEnableCapture(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.capture.enable");
    private async void OnSaveCaptureRules(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.capture.rules");
    private async void OnEdit(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.edit");
    private async void OnCancelEdit(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.edit.cancel");
    private async void OnDiscardEdit(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.edit.discard");
    private async void OnKeepEditing(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.edit.keep");
    private async void OnAddEmail(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.email.add");
    private async void OnAddPhone(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.phone.add");
    private async void OnRemoveEmail(object? sender, RoutedEventArgs e) => await RemoveFieldAsync(sender, "contacts.email.remove");
    private async void OnRemovePhone(object? sender, RoutedEventArgs e) => await RemoveFieldAsync(sender, "contacts.phone.remove");
    private async Task RemoveFieldAsync(object? sender, string command) { if (sender is Button { Tag: ContactField field }) { pendingField = field; try { await commands.ExecuteAsync(command); } finally { pendingField = null; } } }
    private async void OnSendEmail(object? sender, RoutedEventArgs e) => await AddressActionAsync(sender, "contacts.email.send");
    private async void OnCopyEmail(object? sender, RoutedEventArgs e) => await AddressActionAsync(sender, "contacts.email.copy");
    private async void OnCopyPhone(object? sender, RoutedEventArgs e) => await AddressActionAsync(sender, "contacts.phone.copy");
    private async Task AddressActionAsync(object? sender, string command) { pendingAddress = (sender as Button)?.Tag as string; try { await commands.ExecuteAsync(command); } finally { pendingAddress = null; } }
    private async void OnImport(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.import");
    private async void OnExport(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.export");
    private async void OnSearch(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.search");
    private async void OnNew(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.new");
    private async void OnSave(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.save");
    private async void OnDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.delete");
    private async void OnConfirmDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.delete.confirm");
    private async void OnCancelDelete(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("contacts.delete.cancel");
}
