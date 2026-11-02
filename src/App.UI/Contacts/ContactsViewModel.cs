using System.ComponentModel;
using System.Runtime.CompilerServices;
using App.Core.Contacts;
using App.UI.Localization;

namespace App.UI.Contacts;

public sealed class ContactsViewModel(ILocalContactStore store) : INotifyPropertyChanged
{
    private IReadOnlyList<LocalContact> items = []; private LocalContact? selected; private string name = "", emails = "", phones = "", notes = "", search = "", status = "LocalWorkspaceNotice"; private bool busy, confirmDelete; private int version;
    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<LocalContact> Items { get => items; private set => Set(ref items, value); }
    public LocalContact? Selected { get => selected; set { if (Set(ref selected, value)) { ConfirmDelete = false; DisplayName = value?.DisplayName ?? ""; Emails = string.Join("\n", value?.Emails ?? []); Phones = string.Join("\n", value?.Phones ?? []); Notes = value?.Notes ?? ""; } } }
    public string DisplayName { get => name; set => Set(ref name, value); }
    public string Emails { get => emails; set => Set(ref emails, value); }
    public string Phones { get => phones; set => Set(ref phones, value); }
    public string Notes { get => notes; set => Set(ref notes, value); }
    public string Search { get => search; set => Set(ref search, value); }
    public bool IsBusy { get => busy; private set { Set(ref busy, value); Changed(nameof(CanEdit)); } }
    public bool CanEdit => !busy;
    public bool ConfirmDelete { get => confirmDelete; private set => Set(ref confirmDelete, value); }
    public void RefreshCulture() => Changed(nameof(Status));
    public string Status => ResourceLocalizationService.Shared.GetString(status);
    public void New() { Selected = null; DisplayName = ""; Emails = ""; Phones = ""; Notes = ""; ConfirmDelete = false; }
    public void RequestDelete() { ConfirmDelete = Selected is not null; }
    public void CancelDelete() { ConfirmDelete = false; }
    public Task RefreshAsync() => RunAsync(async () =>
    {
        var current = ++version; var found = await Task.Run(() => store.ListAsync(Search));
        if (current == version) { var id = Selected?.Id; Items = found; Selected = found.FirstOrDefault(c => c.Id == id); }
    });
    public Task SaveAsync() => RunAsync(async () =>
    {
        static string[] Lines(string value) => value.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var contact = new LocalContact(Selected?.Id ?? 0, DisplayName, Lines(Emails), Lines(Phones), Notes);
        var id = await Task.Run(() => store.SaveAsync(contact)); Items = await Task.Run(() => store.ListAsync(Search)); Selected = Items.FirstOrDefault(c => c.Id == id); status = "LocalWorkspaceSaved";
    });
    public Task DeleteAsync() => RunAsync(async () =>
    {
        if (!ConfirmDelete || Selected is not { } item) return;
        await Task.Run(() => store.DeleteAsync(item.Id)); New(); Items = await Task.Run(() => store.ListAsync(Search)); status = "LocalWorkspaceDeleted";
    });
    private async Task RunAsync(Func<Task> action)
    {
        if (IsBusy) return; IsBusy = true;
        try { await action(); }
        catch (ArgumentException) { status = "LocalWorkspaceInvalid"; }
        catch { status = "StatusError"; }
        finally { IsBusy = false; Changed(nameof(Status)); }
    }
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? property = null) { if (EqualityComparer<T>.Default.Equals(field, value)) return false; field = value; Changed(property); return true; }
    private void Changed([CallerMemberName] string? property = null) => PropertyChanged?.Invoke(this, new(property));
}
