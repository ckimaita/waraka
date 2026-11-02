using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using App.Core.Contacts;
using App.UI.Localization;
using App.UI.Presentation;

namespace App.UI.Contacts;

public sealed class ContactField(string value) : INotifyPropertyChanged
{
    private string text = value;
    public string Value { get => text; set { value ??= ""; if (text == value) return; text = value; PropertyChanged?.Invoke(this, new(nameof(Value))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed record ContactListRow(LocalContact Contact)
{
    public string DisplayName => Contact.DisplayName;
    public string Initials => MetadataText.Format(Contact.DisplayName, "initials");
    public string SourceLabel => ContactOriginText.Format(Contact);
    public string Subtitle => Contact.Emails.FirstOrDefault() ?? Contact.Phones.FirstOrDefault() ?? ResourceLocalizationService.Shared.GetString("ContactsNoAddress");
}
public static class ContactOriginText
{
    public static string Format(LocalContact? contact)
    {
        if (contact is null) return ""; var strings = ResourceLocalizationService.Shared;
        var key = contact.Origins.HasFlag(ContactOrigins.Manual) ? "ContactsOriginManual" : contact.Origins.HasFlag(ContactOrigins.Imported) ? "ContactsOriginImported" : contact.Origins.HasFlag(ContactOrigins.Synced) ? "ContactsOriginSynced" : (contact.Origins & (ContactOrigins.AutomaticIncoming | ContactOrigins.AutomaticOutgoing)) != 0 ? "ContactsOriginAutomatic" : "ContactsOriginUnknown";
        var label = strings.GetString(key); return key == "ContactsOriginAutomatic" && contact.Reviewed ? strings.Format("ContactsOriginReviewed", label) : label;
    }
}
public sealed class ContactsViewModel(ILocalContactStore store, IContactDocumentCodec? documents = null, IAutomaticContactSettings? captureSettings = null, IContactActivityService? activityService = null) : INotifyPropertyChanged
{
    private IReadOnlyList<LocalContact> items = []; private IReadOnlyList<ContactListRow> rows = []; private LocalContact? selected, editingContact, returnContact;
    private string name = "", notes = "", search = "", status = "LocalWorkspaceNotice"; private bool busy, editing, confirmDelete, confirmDiscard, hasMore;
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Func<string, Task>? ComposeRequested;
    public IReadOnlyList<LocalContact> Items { get => items; private set { Set(ref items, value); rows = value.Select(c => new ContactListRow(c)).ToArray(); Changed(nameof(Rows)); Changed(nameof(SelectedRow)); Changed(nameof(PageSummary)); } }
    public IReadOnlyList<ContactListRow> Rows => rows;
    public ContactListRow? SelectedRow { get => rows.FirstOrDefault(r => r.Contact.Id == Selected?.Id); set => Selected = value?.Contact; }
    public LocalContact? Selected
    {
        get => selected;
        set
        {
            if (IsEditing) { Changed(nameof(SelectedRow)); return; }
            if (!Set(ref selected, value)) return;
            ConfirmDelete = false; LoadFields(value); Changed(nameof(SelectedRow)); RefreshState(); ActivityTask = LoadActivityAsync();
        }
    }
    private int activityVersion;
    private ContactActivity activity = new([], [], 0); private bool activityLoading; private bool activityFailed;
    public Task ActivityTask { get; private set; } = Task.CompletedTask;
    public bool HasActivityService => activityService is not null;
    public IReadOnlyList<ContactMessage> RecentMessages => activity.Messages;
    public IReadOnlyList<App.Core.Mail.AttachmentOccurrence> RecentFiles => activity.Files;
    public string FilesSummary => ResourceLocalizationService.Shared.Format("ContactsViewAllFiles", activity.FileCount);
    public bool NoRecentMessages => !activityLoading && !activityFailed && RecentMessages.Count == 0;
    public bool NoRecentFiles => !activityLoading && !activityFailed && RecentFiles.Count == 0;
    public bool CanViewFiles => CanBrowse && activity.HasAccount && !activityLoading && !activityFailed;
    public string ActivityNotice => ResourceLocalizationService.Shared.GetString(activityLoading ? "StatusLoading" : activityFailed ? "StatusError" : !activity.HasAccount ? "ContactsActivityNoAccount" : "ContactsActivityLocalNotice");
    public event Func<ContactMessage, Task>? MessageRequested;
    public event Func<long, Task>? FilesRequested;
    public void InvalidateActivity() { activityVersion++; activity = new([], [], 0); activityLoading = false; activityFailed = false; NotifyActivity(); }
    public Task RefreshActivityAsync() => ActivityTask = LoadActivityAsync();
    private async Task LoadActivityAsync()
    {
        var version = ++activityVersion; var id = Selected?.Id; activity = new([], [], 0); activityLoading = id is not null && activityService is not null; activityFailed = false; NotifyActivity();
        if (id is null || activityService is null) return;
        try { var result = await Task.Run(() => activityService.LoadAsync(id.Value)); if (version == activityVersion && Selected?.Id == id) activity = result; }
        catch { if (version == activityVersion) activityFailed = true; }
        finally { if (version == activityVersion) { activityLoading = false; NotifyActivity(); } }
    }
    private void NotifyActivity() { foreach (var property in new[] { nameof(RecentMessages), nameof(RecentFiles), nameof(FilesSummary), nameof(ActivityNotice), nameof(NoRecentFiles), nameof(NoRecentMessages), nameof(CanViewFiles) }) Changed(property); }
    public async Task OpenMessageAsync(ContactMessage? message) { if (CanBrowse && message is not null && RecentMessages.Contains(message) && MessageRequested is { } action) await action(message); }
    public async Task OpenFileMessageAsync(App.Core.Mail.AttachmentOccurrence? file) { if (CanBrowse && file is not null && RecentFiles.Contains(file) && MessageRequested is { } action) await action(new(file.MessageId, file.FolderId, file.Subject, file.Received)); }
    public async Task ViewFilesAsync() { if (CanViewFiles && Selected is { } contact && FilesRequested is { } action) await action(contact.Id); }
    public ObservableCollection<ContactField> EmailFields { get; } = [];
    public ObservableCollection<ContactField> PhoneFields { get; } = [];
    public string DisplayName { get => name; set { if (Set(ref name, value ?? "")) RefreshState(); } }
    public string Notes { get => notes; set { if (Set(ref notes, value ?? "")) RefreshState(); } }
    public string Emails { get => string.Join("\n", EmailFields.Select(f => f.Value).Where(v => !string.IsNullOrWhiteSpace(v))); set => ReplaceFields(EmailFields, Lines(value)); }
    public string Phones { get => string.Join("\n", PhoneFields.Select(f => f.Value).Where(v => !string.IsNullOrWhiteSpace(v))); set => ReplaceFields(PhoneFields, Lines(value)); }
    public string Search { get => search; set => Set(ref search, value ?? ""); }
    private TaskCompletionSource idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task WaitForIdleAsync() => IsBusy ? idle.Task : Task.CompletedTask;
    public bool IsBusy { get => busy; private set { if (busy == value) return; if (value) idle = new(TaskCreationOptions.RunContinuationsAsynchronously); Set(ref busy, value); if (!value) idle.TrySetResult(); RefreshState(); } }
    public bool CanEdit => !busy;
    public bool CanBrowse => !busy && !IsEditing;
    public bool IsEditing { get => editing; private set { Set(ref editing, value); RefreshState(); } }
    public bool HasContact => Selected is not null && !IsEditing;
    public bool HasEmails => Selected?.Emails.Count > 0;
    public bool HasPhones => Selected?.Phones.Count > 0;
    public bool HasNotes => !string.IsNullOrEmpty(Selected?.Notes);
    public bool ShowEmptyDetail => Selected is null && !IsEditing;
    public bool IsDirty => IsEditing && (DisplayName != (editingContact?.DisplayName ?? "") || Notes != (editingContact?.Notes ?? "") || Emails != string.Join("\n", editingContact?.Emails ?? []) || Phones != string.Join("\n", editingContact?.Phones ?? []));
    public bool CanSave => !busy && IsEditing && !string.IsNullOrWhiteSpace(DisplayName);
    public bool CanAddEmail => CanEdit && IsEditing && EmailFields.Count < 20;
    public bool CanAddPhone => CanEdit && IsEditing && PhoneFields.Count < 20;
    public bool ConfirmDelete { get => confirmDelete; private set => Set(ref confirmDelete, value); }
    public bool ConfirmDiscard { get => confirmDiscard; private set => Set(ref confirmDiscard, value); }
    public string EditorTitle => ResourceLocalizationService.Shared.GetString(editingContact is null ? "LocalContactNew" : "ContactsEdit");
    public string Initials => MetadataText.Format(Selected?.DisplayName, "initials");
    private int originFilterIndex;
    public int OriginFilterIndex { get => originFilterIndex; set => Set(ref originFilterIndex, value); }
    private ContactOriginFilter OriginFilter => Enum.IsDefined(typeof(ContactOriginFilter), OriginFilterIndex) ? (ContactOriginFilter)OriginFilterIndex : ContactOriginFilter.All;
    public string OriginLabel => ContactOriginText.Format(Selected);
    public bool HasCaptureSettings => captureSettings is not null;
    private bool captureEnabled; private string excludedParts = ""; private bool captureSettingsLoaded;
    public bool CaptureEnabled { get => captureEnabled; private set => Set(ref captureEnabled, value); }
    public string ExcludedParts { get => excludedParts; set => Set(ref excludedParts, value ?? ""); }
    public string CaptureStatus => ResourceLocalizationService.Shared.GetString(CaptureEnabled ? "ContactsCaptureEnabled" : "ContactsCapturePaused");
    private async Task LoadCaptureSettingsAsync(bool refreshParts)
    {
        if (captureSettings is null) return; var settings = await Task.Run(() => captureSettings.GetAsync()); CaptureEnabled = settings.Enabled;
        if (refreshParts || !captureSettingsLoaded) ExcludedParts = string.Join("\n", settings.ExcludedLocalParts); captureSettingsLoaded = true; Changed(nameof(CaptureStatus));
    }
    public Task SetCaptureEnabledAsync(bool enabled) => RunAsync(async () =>
    {
        if (captureSettings is null) return; var previous = await Task.Run(() => captureSettings.GetAsync()); await Task.Run(() => captureSettings.SaveAsync(enabled, previous.ExcludedLocalParts)); await LoadCaptureSettingsAsync(false); status = "ContactsCaptureSettingsSaved";
    });
    public Task SaveCaptureRulesAsync() => RunAsync(async () =>
    {
        if (captureSettings is null) return; var parts = Lines(ExcludedParts); var current = await Task.Run(() => captureSettings.GetAsync()); await Task.Run(() => captureSettings.SaveAsync(current.Enabled, parts)); await LoadCaptureSettingsAsync(true); status = "ContactsCaptureSettingsSaved";
    });
    public string PageSummary => ResourceLocalizationService.Shared.Format(hasMore ? "ContactsFirstMatches" : "ContactsMatchCount", Items.Count);
    public string Status => ResourceLocalizationService.Shared.GetString(status);
    public void RefreshCulture() { rows = items.Select(c => new ContactListRow(c)).ToArray(); Changed(nameof(Rows)); Changed(nameof(SelectedRow)); Changed(nameof(Status)); Changed(nameof(TransferResult)); Changed(nameof(CaptureStatus)); NotifyActivity(); RefreshState(); }
    private static string[] Lines(string value) => value.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private void ReplaceFields(ObservableCollection<ContactField> fields, IEnumerable<string> values)
    {
        foreach (var field in fields) field.PropertyChanged -= OnFieldChanged; fields.Clear();
        foreach (var value in values) AddField(fields, value);
        if (fields.Count == 0) AddField(fields, "");
        Changed(nameof(Emails)); Changed(nameof(Phones)); RefreshState();
    }
    private void AddField(ObservableCollection<ContactField> fields, string value) { var field = new ContactField(value); field.PropertyChanged += OnFieldChanged; fields.Add(field); }
    private void OnFieldChanged(object? sender, PropertyChangedEventArgs e) { Changed(nameof(Emails)); Changed(nameof(Phones)); RefreshState(); }
    public void AddEmail() { if (CanAddEmail) { AddField(EmailFields, ""); RefreshState(); } }
    public void AddPhone() { if (CanAddPhone) { AddField(PhoneFields, ""); RefreshState(); } }
    public void RemoveEmail(ContactField field) => RemoveField(EmailFields, field);
    public void RemovePhone(ContactField field) => RemoveField(PhoneFields, field);
    private void RemoveField(ObservableCollection<ContactField> fields, ContactField field) { if (IsBusy || !IsEditing || !fields.Contains(field)) return; field.PropertyChanged -= OnFieldChanged; fields.Remove(field); RefreshState(); }
    private void LoadFields(LocalContact? contact) { DisplayName = contact?.DisplayName ?? ""; Notes = contact?.Notes ?? ""; ReplaceFields(EmailFields, contact?.Emails ?? []); ReplaceFields(PhoneFields, contact?.Phones ?? []); }
    public void New()
    {
        if (!CanBrowse) return; returnContact = Selected; Selected = null; editingContact = null; LoadFields(null); ConfirmDelete = false; ConfirmDiscard = false; IsEditing = true;
    }
    public void Edit()
    {
        if (!CanBrowse || Selected is not { } contact) return; returnContact = contact; editingContact = contact; LoadFields(contact); ConfirmDelete = false; ConfirmDiscard = false; IsEditing = true;
    }
    public void CancelEdit() { if (!IsEditing || IsBusy) return; if (IsDirty) ConfirmDiscard = true; else DiscardEdit(); }
    public void KeepEditing() => ConfirmDiscard = false;
    public void DiscardEdit() { if (IsBusy) return; IsEditing = false; ConfirmDiscard = false; editingContact = null; Selected = returnContact; LoadFields(Selected); RefreshState(); }
    public void RequestDelete() { if (CanBrowse) ConfirmDelete = Selected is not null; }
    public void CancelDelete() => ConfirmDelete = false;
    public Task RefreshAsync() => IsEditing ? Task.CompletedTask : RunAsync(async () => { await ReloadAsync(Selected?.Id); await LoadCaptureSettingsAsync(false); await RefreshActivityAsync(); });
    private async Task ReloadAsync(long? preferred, bool keepSavedContact = false)
    {
        var query = Search; var filter = OriginFilter; var found = await Task.Run(() => store.ListByOriginAsync(query, filter, 201)); hasMore = found.Count > 200; Items = found.Take(200).ToArray(); Selected = Items.FirstOrDefault(c => c.Id == preferred);
        if (keepSavedContact && Selected is null && preferred is { } id) Selected = await Task.Run(() => store.FindAsync(id));
    }
    public Task SaveAsync() => !IsEditing || !CanSave ? Task.CompletedTask : RunAsync(async () =>
    {
        var contact = new LocalContact(editingContact?.Id ?? 0, DisplayName, Lines(Emails), Lines(Phones), Notes, editingContact?.Uid, editingContact?.RawVCard);
        var id = await Task.Run(() => store.SaveAsync(contact)); IsEditing = false; ConfirmDiscard = false; editingContact = null; await ReloadAsync(id, true); status = "LocalWorkspaceSaved";
    });
    public Task DeleteAsync() => RunAsync(async () =>
    {
        if (IsEditing || !ConfirmDelete || Selected is not { } item) return; await Task.Run(() => store.DeleteAsync(item.Id)); Selected = null; await ReloadAsync(null); status = "LocalWorkspaceDeleted";
    });
    public async Task SendEmailAsync(string? address = null)
    {
        if (!CanBrowse || Selected is not { } contact) return; address ??= contact.Emails.FirstOrDefault();
        if (address is null || !contact.Emails.Contains(address, StringComparer.Ordinal) || address.Any(char.IsControl) || ComposeRequested is not { } compose) return;
        await compose(address);
    }
    public Task ImportAsync(Stream input) => IsEditing ? Task.CompletedTask : RunAsync(async () =>
    {
        if (documents is null) throw new InvalidOperationException();
        var imported = await Task.Run(async () =>
        {
            using var buffer = new MemoryStream(); var chunk = new byte[65536]; int count;
            while ((count = await input.ReadAsync(chunk)) > 0) { if (buffer.Length + count > 2_097_152) throw new ArgumentException(); await buffer.WriteAsync(chunk.AsMemory(0, count)); }
            var raw = new System.Text.UTF8Encoding(false, true).GetString(buffer.ToArray()); var contacts = documents.ReadMany(raw); return await store.ImportAsync(contacts);
        });
        await ReloadAsync(null); Selected = null; status = "ContactsImported";
        importResult = imported; Changed(nameof(TransferResult));
    });
    private ContactImportResult? importResult;
    public string TransferResult => importResult is { } result ? ResourceLocalizationService.Shared.Format("ContactsImportedCounts", result.Added, result.Skipped) : "";
    public void ActionUnavailable() { status = "ContactsActionUnavailable"; Changed(nameof(Status)); }
    public void ReportExported() { status = "ContactsExported"; Changed(nameof(Status)); }
    public void TransferFailed() { status = "ContactsTransferFailed"; Changed(nameof(Status)); }
    public async Task<byte[]?> ExportAsync()
    {
        if (IsBusy || IsEditing || documents is null) return null; IsBusy = true;
        try
        {
            return await Task.Run(async () =>
            {
                var contacts = await store.ListByOriginAsync(Search, OriginFilter, 1001); if (contacts.Count is 0 or > 1000) throw new ArgumentException();
                var raw = documents.WriteMany(contacts); var bytes = new System.Text.UTF8Encoding(false, true).GetBytes(raw); if (bytes.Length > 2_097_152) throw new ArgumentException(); return bytes;
            });
        }
        catch { status = "ContactsTransferFailed"; return null; }
        finally { IsBusy = false; Changed(nameof(Status)); }
    }
    private async Task RunAsync(Func<Task> action)
    {
        if (IsBusy) return; IsBusy = true; status = "StatusLoading"; Changed(nameof(Status));
        try { await action(); if (status == "StatusLoading") status = "StatusReady"; }
        catch (ArgumentException e) { status = e.Message == "ContactsVCardInvalid" ? "ContactsVCardInvalid" : e.Message == "ContactsCaptureInvalidRules" ? "ContactsCaptureInvalidRules" : "LocalWorkspaceInvalid"; }
        catch { status = "StatusError"; }
        finally { IsBusy = false; Changed(nameof(Status)); }
    }
    private void RefreshState()
    {
        foreach (var property in new[] { nameof(CanEdit), nameof(CanBrowse), nameof(HasContact), nameof(HasEmails), nameof(HasPhones), nameof(HasNotes), nameof(ShowEmptyDetail), nameof(IsDirty), nameof(CanSave), nameof(CanAddEmail), nameof(CanAddPhone), nameof(EditorTitle), nameof(Initials), nameof(OriginLabel), nameof(CanViewFiles) }) Changed(property);
    }
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? property = null) { if (EqualityComparer<T>.Default.Equals(field, value)) return false; field = value; Changed(property); return true; }
    private void Changed([CallerMemberName] string? property = null) => PropertyChanged?.Invoke(this, new(property));
}
