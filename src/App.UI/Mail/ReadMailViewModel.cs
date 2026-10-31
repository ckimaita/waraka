using System.ComponentModel;
using System.Runtime.CompilerServices;
using App.Core.Mail;
using App.Core.Providers;
using App.Core.Time;
using NodaTime;

namespace App.UI.Mail;

public sealed class ReadMailViewModel(IReadMailService mailService, IAppClock clock, IRemoteContentPolicy? remotePolicy = null, IMailActionService? actions = null) : INotifyPropertyChanged
{
    private IReadOnlyList<MailFolder> folders = [];
    private MailFolder? selectedFolder;
    private IReadOnlyList<MailMessage> messages = [];
    private MailMessage? selectedMessage;
    private MailMessageBody? selectedMessageBody;
    private int selectedIndex = -1;
    private bool blockRemoteImages = true;
    private string searchQuery = string.Empty;
    private bool loadingMore;
    private int loadedFolderRows;
    private bool showPlainText;
    public bool ShowPlainText { get => showPlainText; set => SetField(ref showPlainText, value); }
    private int loadVersion, bodyVersion, foldersVersion;
    private readonly HashSet<string> remoteImageSenders = new(StringComparer.OrdinalIgnoreCase);

    public int SortIndex { get; set; }
    public bool UnreadFirst { get; set; }
    public bool HasAttachmentFilter { get; set; }
    public string SenderFilter { get; set; } = "";
    public string FromDateFilter { get; set; } = "";
    public string ThroughDateFilter { get; set; } = "";
    public string FilterStatus { get; private set; } = "";
    private MailQuery appliedQuery = new();
    public IReadOnlyList<string> SortLabels => new[] { "MailSortDate", "MailSortSender", "MailSortSubject", "MailSortSize" }.Select(Localization.ResourceLocalizationService.Shared.GetString).ToArray();
    public void RefreshCulture() { OnPropertyChanged(nameof(SortLabels)); OnPropertyChanged(nameof(SmimeStatus)); }
    public async Task ApplyFiltersAsync()
    {
        var start = ParseFilterDate(FromDateFilter); var end = ParseFilterDate(ThroughDateFilter);
        if (start.Invalid || end.Invalid || start.Value is { } from && end.Value is { } through && from > through)
        {
            FilterStatus = Localization.ResourceLocalizationService.Shared.GetString("MailInvalidDates"); OnPropertyChanged(nameof(FilterStatus)); return;
        }
        appliedQuery = new(SearchQuery, SenderFilter, start.Value, end.Value?.Plus(Duration.FromDays(1)), HasAttachmentFilter, Enum.IsDefined(typeof(MailSort), SortIndex) ? (MailSort)SortIndex : MailSort.Date, UnreadFirst);
        FilterStatus = ""; OnPropertyChanged(nameof(FilterStatus));
        if (SelectedFolder is { } folder) await LoadAsync(folder.Id);
    }
    private static (Instant? Value, bool Invalid) ParseFilterDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return (null, false);
        var parsed = NodaTime.Text.LocalDatePattern.Iso.Parse(value);
        return parsed.Success && parsed.Value.Year < 9999 ? (parsed.Value.AtMidnight().InUtc().ToInstant(), false) : (null, true);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ReadMailState State { get; private set; } = new(ReadMailStatus.Idle);
    public IReadOnlyList<string> SelectedIds { get; set; } = [];
    public MailFolder? DestinationFolder { get; set; }
    public string ActionStatus { get; private set; } = "";
    public async Task ApplyActionAsync(MailAction action)
    {
        if (actions is null || SelectedMessage is null && SelectedIds.Count == 0) return;
        try
        {
            var selection = SelectedIds.Count > 0 ? SelectedIds : new[] { SelectedMessage!.Id };
            await actions.ApplyAsync(selection, action, DestinationFolder?.Id);
            ActionStatus = Localization.ResourceLocalizationService.Shared.GetString("MailActionQueued");
            if (SelectedFolder is { } folder) await LoadAsync(folder.Id);
        }
        catch (ArgumentException e) { ActionStatus = Localization.ResourceLocalizationService.Shared.GetString(e.Message is "MailDestinationMissing" or "MailMessageUnavailable" ? e.Message : "StatusError"); }
        catch { ActionStatus = Localization.ResourceLocalizationService.Shared.GetString("StatusError"); }
        OnPropertyChanged(nameof(ActionStatus));
    }

    public IReadOnlyList<MailFolder> Folders
    {
        get => folders;
        private set => SetField(ref folders, value);
    }

    public bool AlwaysLoadRemoteImagesForSender
    {
        get => selectedMessage?.From is { } sender && remoteImageSenders.Contains(sender);
        set
        {
            if (selectedMessage?.From is not { } sender) return;
            if (value) remoteImageSenders.Add(sender);
            else remoteImageSenders.Remove(sender);
            BlockRemoteImages = !value;
            OnPropertyChanged();
        }
    }

    public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
    {
        if (loadingMore || SelectedFolder is null || Messages.Count == 0) return;
        var folderId = SelectedFolder.Id; var version = loadVersion;
        loadingMore = true;
        try
        {
            var additional = await mailService.LoadWindowAsync(
                new MailWindowRequest(folderId, 50, loadedFolderRows.ToString(System.Globalization.CultureInfo.InvariantCulture), appliedQuery), cancellationToken);
            if (version != loadVersion) return;
            loadedFolderRows += additional.Count;
            if (additional.Count > 0)
            {
                Messages = Messages.Concat(additional).DistinctBy(m => m.Id).ToArray();
            }
        }
        catch { State = new(ReadMailStatus.Error); OnPropertyChanged(nameof(State)); }
        finally
        {
            loadingMore = false;
        }
    }

    public MailFolder? SelectedFolder
    {
        get => selectedFolder;
        set
        {
            if (SetField(ref selectedFolder, value) && value is not null)
            {
                _ = LoadAsync(value.Id);
            }
        }
    }

    public bool IsMessageListEmpty => Messages.Count == 0;
    public IReadOnlyList<MailMessage> Messages
    {
        get => messages;
        private set { if (SetField(ref messages, value)) OnPropertyChanged(nameof(IsMessageListEmpty)); }
    }

    public MailMessage? SelectedMessage
    {
        get => selectedMessage;
        set
        {
            if (SetField(ref selectedMessage, value))
            {
                selectedIndex = value is null ? -1 : messages.ToList().IndexOf(value);
                BlockRemoteImages = !AlwaysLoadRemoteImagesForSender;
                _ = LoadBodyAsync(value?.Id);
            }
        }
    }

    public MailMessageBody? SelectedMessageBody
    {
        get => selectedMessageBody;
        private set { if (SetField(ref selectedMessageBody, value)) OnPropertyChanged(nameof(SmimeStatus)); }
    }

    public string SmimeStatus => SelectedMessageBody?.Smime is { } state && state != App.Core.Security.SmimeState.None ? Localization.ResourceLocalizationService.Shared.GetString("SmimeState" + state) : "";
    public bool BlockRemoteImages
    {
        get => blockRemoteImages;
        set
        {
            if (SetField(ref blockRemoteImages, value)) OnPropertyChanged(nameof(AllowRemoteContent));
        }
    }

    public bool AllowRemoteContent => !BlockRemoteImages;

    public string SearchQuery
    {
        get => searchQuery;
        set
        {
            if (SetField(ref searchQuery, value))
            {
                _ = ExecuteSearchAsync(value);
            }
        }
    }

    public Instant LastUpdated { get; private set; }
    public async Task ReloadAccountAsync()
    {
        appliedQuery = appliedQuery with { Text = null };
        loadVersion++; bodyVersion++; foldersVersion++; SelectedIds = []; searchQuery = ""; OnPropertyChanged(nameof(SearchQuery));
        SelectedFolder = null; SelectedMessage = null; SelectedMessageBody = null; Messages = []; Folders = [];
        await LoadFoldersAsync();
    }

    public async Task LoadFoldersAsync(CancellationToken cancellationToken = default)
    {
        var version = ++foldersVersion;
        try
        {
            var loaded = await mailService.LoadFoldersAsync(cancellationToken);
            if (version != foldersVersion) return;
            Folders = loaded;
            if (Folders.Count > 0 && SelectedFolder is null)
            {
                SelectedFolder = Folders.FirstOrDefault(f => f.IsSelectable) ?? Folders[0];
            }
        }
        catch (Exception exception)
        {
            State = new(ReadMailStatus.Error, exception.Message);
            OnPropertyChanged(nameof(State));
        }
    }

    public async Task LoadAsync(string folderId, CancellationToken cancellationToken = default)
    {
        var version = ++loadVersion;
        State = new(ReadMailStatus.Loading);
        OnPropertyChanged(nameof(State));

        try
        {
            var loaded = await mailService.LoadWindowAsync(new MailWindowRequest(folderId, Query: appliedQuery), cancellationToken);
            if (version != loadVersion) return;
            Messages = loaded; loadedFolderRows = loaded.Count; SelectedIds = [];
            selectedIndex = Messages.Count > 0 ? 0 : -1;
            selectedMessage = selectedIndex >= 0 ? Messages[selectedIndex] : null;
            BlockRemoteImages = !AlwaysLoadRemoteImagesForSender;
            OnPropertyChanged(nameof(SelectedMessage));

            State = new(Messages.Count == 0 ? ReadMailStatus.Partial : ReadMailStatus.Ready, LoadedCount: Messages.Count);
            LastUpdated = clock.GetCurrentInstant();
            OnPropertyChanged(nameof(State));
            OnPropertyChanged(nameof(LastUpdated));

            if (selectedMessage is not null)
            {
                await LoadBodyAsync(selectedMessage.Id, cancellationToken);
            }
            else
            {
                SelectedMessageBody = null;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            State = new(ReadMailStatus.Offline, Localization.ResourceLocalizationService.Shared.GetString("StatusOffline"));
            OnPropertyChanged(nameof(State));
        }
        catch (ProviderException exception) when (exception.Kind == ProviderErrorKind.Network)
        {
            State = new(ReadMailStatus.Offline, exception.Message, Messages.Count);
            OnPropertyChanged(nameof(State));
        }
        catch (Exception exception)
        {
            State = new(ReadMailStatus.Error, exception.Message, Messages.Count);
            OnPropertyChanged(nameof(State));
        }
    }

    public async Task ExecuteSearchAsync(string query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            appliedQuery = appliedQuery with { Text = null };
            if (SelectedFolder is not null)
            {
                await LoadAsync(SelectedFolder.Id, cancellationToken);
            }
            return;
        }

        var version = ++loadVersion;
        State = new(ReadMailStatus.Loading);
        OnPropertyChanged(nameof(State));

        try
        {
            appliedQuery = appliedQuery with { Text = query };
            var loaded = SelectedFolder is { } folder
                ? await mailService.LoadWindowAsync(new(folder.Id, 100, Query: appliedQuery), cancellationToken)
                : await mailService.SearchAsync(query, 100, cancellationToken);
            loadedFolderRows = loaded.Count;
            if (version != loadVersion) return;
            Messages = loaded; SelectedIds = [];
            selectedIndex = Messages.Count > 0 ? 0 : -1;
            selectedMessage = selectedIndex >= 0 ? Messages[selectedIndex] : null;
            BlockRemoteImages = !AlwaysLoadRemoteImagesForSender;
            OnPropertyChanged(nameof(SelectedMessage));

            State = new(ReadMailStatus.Ready, LoadedCount: Messages.Count);
            OnPropertyChanged(nameof(State));

            if (selectedMessage is not null)
            {
                await LoadBodyAsync(selectedMessage.Id, cancellationToken);
            }
            else
            {
                SelectedMessageBody = null;
            }
        }
        catch (Exception exception)
        {
            State = new(ReadMailStatus.Error, exception.Message);
            OnPropertyChanged(nameof(State));
        }
    }

    public async Task LoadBodyAsync(string? messageId, CancellationToken cancellationToken = default)
    {
        var version = ++bodyVersion;
        if (string.IsNullOrWhiteSpace(messageId))
        {
            SelectedMessageBody = null;
            return;
        }

        try
        {
            var sender = SelectedMessage?.From;
            var allow = AllowRemoteContent || sender is not null && remotePolicy is not null && await remotePolicy.IsAllowedAsync(sender, cancellationToken);
            var body = await mailService.LoadBodyAsync(messageId, allow, cancellationToken);
            if (SelectedMessage?.Id != messageId || version != bodyVersion) return;
            BlockRemoteImages = !allow;
            SelectedMessageBody = body;
        }
        catch (Exception)
        {
            if (SelectedMessage?.Id != messageId || version != bodyVersion) return;
            SelectedMessageBody = new MailMessageBody(messageId, Localization.ResourceLocalizationService.Shared.GetString("MessageLoadFailed"), null, []);
        }
    }

    public async Task AllowSenderAsync()
    {
        if (SelectedMessage?.From is not { } sender) return;
        if (remotePolicy is not null) await remotePolicy.AllowAsync(sender);
        AlwaysLoadRemoteImagesForSender = true;
        await LoadBodyAsync(SelectedMessage?.Id);
    }
    public async Task OpenMessageAsync(string folderId, string messageId)
    {
        if (Folders.Count == 0) await LoadFoldersAsync();
        selectedFolder = Folders.FirstOrDefault(f => f.Id == folderId); OnPropertyChanged(nameof(SelectedFolder));
        if (selectedFolder is null) return;
        await LoadAsync(folderId);
        var target = Messages.FirstOrDefault(m => m.Id == messageId) ?? await mailService.FindMessageAsync(messageId);
        if (target is null || target.FolderId != folderId) return;
        if (Messages.All(m => m.Id != messageId)) Messages = new[] { target }.Concat(Messages).ToArray();
        selectedMessage = target; selectedIndex = Messages.ToList().IndexOf(target); OnPropertyChanged(nameof(SelectedMessage));
        await LoadBodyAsync(messageId);
    }

    public void MoveSelection(int offset)
    {
        if (Messages.Count == 0) return;
        selectedIndex = Math.Clamp(selectedIndex + offset, 0, Messages.Count - 1);
        SelectedMessage = Messages[selectedIndex];
    }

    public void SelectFirst()
    {
        if (Messages.Count > 0)
        {
            selectedIndex = 0;
            SelectedMessage = Messages[0];
        }
    }

    public void SelectLast()
    {
        if (Messages.Count > 0)
        {
            selectedIndex = Messages.Count - 1;
            SelectedMessage = Messages[^1];
        }
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
