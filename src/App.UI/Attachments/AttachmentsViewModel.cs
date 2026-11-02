using System.ComponentModel;
using System.Runtime.CompilerServices;
using App.Core.Mail;
using App.UI.Localization;
using NodaTime;
using NodaTime.Text;

namespace App.UI.Attachments;

public sealed record AttachmentGroup(string Sender, IReadOnlyList<AttachmentOccurrence> Items, long? MatchingCount = null)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Sender) ? Sender
        : Items.Select(i => i.SenderDisplayName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? Sender;
    public bool HasDisplayName => !string.Equals(DisplayName, Sender, StringComparison.Ordinal);
}
public sealed class AttachmentsViewModel(IAttachmentService service, App.Core.Accounts.IActiveAccountScope? activeAccount = null) : INotifyPropertyChanged
{
    private IReadOnlyList<AttachmentOccurrence> rows = [];
    private AttachmentOccurrence? selected;
    private string search = "", sender = "", from = "", before = "", status = "StatusReady";
    private int offset, displayedOffset; private long total; private bool busy, grid, grouped;
    private byte[]? preview;
    public byte[]? Preview { get => preview; private set => Set(ref preview, value); }
    public async Task PreviewAsync()
    {
        if (Selected is not { } item || IsBusy) return;
        IsBusy = true;
        try { var result = await service.PreviewAsync(item.Id, true); if (Selected?.Id == item.Id) Preview = result; if (result is null) SetStatus("AttachmentPreviewUnavailable"); }
        catch { SetStatus("AttachmentUnavailable"); }
        finally { IsBusy = false; }
    }
    private TaskCompletionSource idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string? messageId; private long? contactId;
    public bool HasExplicitMessageFilter => messageId is not null;
    public bool HasMessageFilter => messageId is not null || contactId is not null;
    public async Task ShowContactAsync(long id) { await ShowMessageAsyncCore(id); }
    private async Task ShowMessageAsyncCore(long id) { while (IsBusy) await idle.Task; messageId = null; contactId = id; Search = Sender = FromDate = BeforeDate = ""; Pdf = Word = Excel = Images = Archives = Other = false; MinimumBytes = MaximumBytes = null; DirectionIndex = SortIndex = 0; foreach (var name in new[] { nameof(HasMessageFilter), nameof(HasExplicitMessageFilter), nameof(Pdf), nameof(Word), nameof(Excel), nameof(Images), nameof(Archives), nameof(Other), nameof(MinimumBytes), nameof(MaximumBytes), nameof(DirectionIndex), nameof(SortIndex) }) Changed(name); await LoadAsync(); }
    public async Task ShowMessageAsync(string id)
    {
        // A scoped message view starts with all of that message's files, regardless of
        // whichever global filters were last used in the attachment workspace.
        while (IsBusy) await idle.Task;
        contactId = null; messageId = id; Search = ""; Sender = ""; FromDate = ""; BeforeDate = "";
        Pdf = Word = Excel = Images = Archives = Other = false;
        MinimumBytes = MaximumBytes = null; DirectionIndex = SortIndex = 0;
        foreach (var name in new[] { nameof(HasMessageFilter), nameof(HasExplicitMessageFilter), nameof(Pdf), nameof(Word), nameof(Excel), nameof(Images), nameof(Archives), nameof(Other), nameof(MinimumBytes), nameof(MaximumBytes), nameof(DirectionIndex), nameof(SortIndex) }) Changed(name);
        await LoadAsync();
    }
    public async Task ClearMessageFilterAsync() { while (IsBusy) await idle.Task; messageId = null; contactId = null; Changed(nameof(HasMessageFilter)); Changed(nameof(HasExplicitMessageFilter)); await LoadAsync(); }
    public string Search { get => search; set => Set(ref search, value); }
    public string Sender { get => sender; set => Set(ref sender, value); }
    public string FromDate { get => from; set => Set(ref from, value); }
    public string BeforeDate { get => before; set => Set(ref before, value); }
    public long? MinimumBytes { get; set; }
    public long? MaximumBytes { get; set; }
    public bool Pdf { get; set; }
    public bool Word { get; set; }
    public bool Excel { get; set; }
    public bool Images { get; set; }
    public bool Archives { get; set; }
    public bool Other { get; set; }
    public int DirectionIndex { get; set; }
    public int SortIndex { get; set; }
    public IReadOnlyList<AttachmentOccurrence> Rows { get => rows; private set { Set(ref rows, value); Changed(nameof(Groups)); Changed(nameof(IsEmpty)); } }
    public IReadOnlyList<AttachmentGroup> Groups => Rows.GroupBy(r => r.SenderGroupKey ?? r.Sender ?? "", StringComparer.Ordinal)
        .Select(g => new AttachmentGroup(g.First().Sender ?? "", g.ToArray(), g.First().SenderMatchCount)).ToArray();
    public AttachmentOccurrence? Selected { get => selected; set { Set(ref selected, value); Preview = value?.Thumbnail; Changed(nameof(CanUseSelection)); } }
    public bool CanUseSelection => Selected is not null && !IsBusy;
    public bool IsGrid { get => grid; private set { Set(ref grid, value); Changed(nameof(IsList)); } }
    public bool IsGrouped { get => grouped; private set { Set(ref grouped, value); Changed(nameof(IsList)); } }
    public bool IsList => !IsGrid && !IsGrouped;
    public bool IsEmpty => Rows.Count == 0 && !IsBusy;
    public bool CanGoNext => !IsBusy && displayedOffset + 100 < total;
    public bool CanGoPrevious => !IsBusy && displayedOffset > 0;
    public string PageSummary => Rows.Count > 0
        ? ResourceLocalizationService.Shared.Format("AttachmentPageRange", displayedOffset + 1L, displayedOffset + (long)Rows.Count, total)
        : ResourceLocalizationService.Shared.GetString(total > 0 ? "AttachmentPageEmpty" : "NoAttachments");
    public bool IsBusy { get => busy; private set { if (busy == value) return; if (value) idle = new(TaskCreationOptions.RunContinuationsAsynchronously); Set(ref busy, value); if (!value) idle.TrySetResult(); Changed(nameof(IsEmpty)); Changed(nameof(CanUseSelection)); Changed(nameof(CanGoNext)); Changed(nameof(CanGoPrevious)); Changed(nameof(PageSummary)); } }
    public string Status => ResourceLocalizationService.Shared.GetString(status);
    public string Count => ResourceLocalizationService.Shared.Format("AttachmentCount", total);
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Func<AttachmentOccurrence, Task>? GoToMessage;
    public async Task LoadAsync(bool reset = true)
    {
        if (IsBusy) return; var selectedId = Selected?.Id; if (reset) offset = 0; IsBusy = true; SetStatus("StatusLoading");
        try
        {
            var types = new[] { (Pdf, "pdf"), (Word, "word"), (Excel, "excel"), (Images, "images"), (Archives, "archives"), (Other, "other") }.Where(p => p.Item1).Select(p => p.Item2).ToArray();
            var page = await service.QueryAsync(new(Search, messageId is not null ? (DirectionIndex == 1 ? "received" : DirectionIndex == 2 ? "sent" : null) : null, types,
                string.IsNullOrWhiteSpace(Sender) ? null : Sender.Trim(), ParseDate(FromDate), ParseDate(BeforeDate), MinimumBytes, MaximumBytes,
                SortIndex switch { 1 => "name", 2 => "size", 3 => "type", _ => "newest" }, offset, 100, IsGrouped, messageId, contactId));
            Rows = page.Items; Selected = Rows.FirstOrDefault(row => row.Id == selectedId); displayedOffset = offset; total = page.Total; SetStatus("StatusReady"); Changed(nameof(Count));
        }
        catch (FormatException) { SetStatus("AttachmentInvalidFilters"); }
        catch { SetStatus("StatusError"); }
        finally { IsBusy = false; }
    }
    private static Instant? ParseDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var parsed = LocalDatePattern.Iso.Parse(value); if (!parsed.Success) throw new FormatException();
        return parsed.Value.AtMidnight().InUtc().ToInstant();
    }
    public Task ChangeViewAsync(string mode) { IsGrid = mode == "grid"; IsGrouped = mode == "sender"; return LoadAsync(); }
    public Task NextAsync() { if (!CanGoNext) return Task.CompletedTask; offset = displayedOffset + 100; return LoadAsync(false); }
    public Task PreviousAsync() { if (!CanGoPrevious) return Task.CompletedTask; offset = Math.Max(0, displayedOffset - 100); return LoadAsync(false); }
    public Task OpenMessageAsync() => Selected is { } item && GoToMessage is { } go ? go(item) : Task.CompletedTask;
    public async Task ExportAsync(Stream destination)
    {
        if (Selected is null || IsBusy) throw new InvalidOperationException();
        var item = Selected; IsBusy = true;
        try { await service.CopyToAsync(item.Id, destination); SetStatus("AttachmentSaved"); }
        catch { SetStatus("AttachmentUnavailable"); throw; }
        finally { IsBusy = false; }
    }
    public void SetStatus(string key) { status = key; Changed(nameof(Status)); }
    public async Task HandoffAsync(AttachmentOccurrence item, IAttachmentHandoff handoff, string? savePath,
        Func<AttachmentHandoffPrompt, Task<bool>> confirm, Func<string, Task<bool>> launch, CancellationToken token = default)
    {
        if (IsBusy) return;
        var account = activeAccount?.AccountId;
        IsBusy = true;
        try
        {
            var result = await handoff.ExecuteAsync(item, savePath, (stream, cancellation) => service.CopyToAsync(item.Id, stream, cancellation),
                confirm, launch, () => activeAccount?.AccountId == account && !token.IsCancellationRequested, token);
            SetStatus(result switch
            {
                AttachmentHandoffResult.Saved => "AttachmentSaved",
                AttachmentHandoffResult.Opened => "AttachmentOpened",
                AttachmentHandoffResult.Cancelled => "StatusReady",
                AttachmentHandoffResult.SaveOnly => "AttachmentSaveOnly",
                AttachmentHandoffResult.NativeRejected => "AttachmentNativeRejected",
                AttachmentHandoffResult.ProtectionUnavailable => "AttachmentOriginUnavailable",
                AttachmentHandoffResult.Changed => "AttachmentChanged",
                _ => "AttachmentUnavailable"
            });
        }
        catch (OperationCanceledException) { SetStatus("StatusReady"); }
        catch { SetStatus("AttachmentUnavailable"); }
        finally { IsBusy = false; }
    }
    public void RefreshCulture() { Changed(nameof(Status)); Changed(nameof(Count)); Changed(nameof(PageSummary)); }
    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null) { if (EqualityComparer<T>.Default.Equals(field, value)) return; field = value; Changed(name); }
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}
