using System.ComponentModel;
using System.Runtime.CompilerServices;
using App.Core.Mail;
using App.UI.Localization;
using NodaTime;
using NodaTime.Text;

namespace App.UI.Attachments;

public sealed record AttachmentGroup(string Sender, IReadOnlyList<AttachmentOccurrence> Items);
public sealed class AttachmentsViewModel(IAttachmentService service) : INotifyPropertyChanged
{
    private IReadOnlyList<AttachmentOccurrence> rows = [];
    private AttachmentOccurrence? selected;
    private string search = "", sender = "", from = "", before = "", status = "StatusReady";
    private int offset; private long total; private bool busy, grid, grouped;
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
    public IReadOnlyList<AttachmentGroup> Groups => Rows.GroupBy(r => r.Sender ?? "").Select(g => new AttachmentGroup(g.Key, g.ToArray())).ToArray();
    public AttachmentOccurrence? Selected { get => selected; set { Set(ref selected, value); Preview = value?.Thumbnail; Changed(nameof(CanUseSelection)); } }
    public bool CanUseSelection => Selected is not null && !IsBusy;
    public bool IsGrid { get => grid; private set { Set(ref grid, value); Changed(nameof(IsList)); } }
    public bool IsGrouped { get => grouped; private set { Set(ref grouped, value); Changed(nameof(IsList)); } }
    public bool IsList => !IsGrid && !IsGrouped;
    public bool IsEmpty => Rows.Count == 0 && !IsBusy;
    public bool IsBusy { get => busy; private set { Set(ref busy, value); Changed(nameof(IsEmpty)); Changed(nameof(CanUseSelection)); } }
    public string Status => ResourceLocalizationService.Shared.GetString(status);
    public string Count => ResourceLocalizationService.Shared.Format("AttachmentCount", total);
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Func<AttachmentOccurrence, Task>? GoToMessage;
    public async Task LoadAsync(bool reset = true)
    {
        if (IsBusy) return; if (reset) offset = 0; IsBusy = true;
        try
        {
            var types = new[] { (Pdf, "pdf"), (Word, "word"), (Excel, "excel"), (Images, "images"), (Archives, "archives"), (Other, "other") }.Where(p => p.Item1).Select(p => p.Item2).ToArray();
            var page = await service.QueryAsync(new(Search, DirectionIndex == 1 ? "received" : DirectionIndex == 2 ? "sent" : null, types,
                string.IsNullOrWhiteSpace(Sender) ? null : Sender.Trim(), ParseDate(FromDate), ParseDate(BeforeDate), MinimumBytes, MaximumBytes,
                SortIndex switch { 1 => "name", 2 => "size", 3 => "type", _ => "newest" }, offset, 100, IsGrouped));
            Selected = null; Rows = page.Items; total = page.Total; SetStatus("StatusReady"); Changed(nameof(Count));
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
    public Task NextAsync() { if (IsBusy || offset + 100 >= total) return Task.CompletedTask; offset += 100; return LoadAsync(false); }
    public Task PreviousAsync() { if (IsBusy) return Task.CompletedTask; offset = Math.Max(0, offset - 100); return LoadAsync(false); }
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
    public void RefreshCulture() { Changed(nameof(Status)); Changed(nameof(Count)); }
    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null) { if (EqualityComparer<T>.Default.Equals(field, value)) return; field = value; Changed(name); }
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}
