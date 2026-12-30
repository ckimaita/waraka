using System.ComponentModel;
using System.Runtime.CompilerServices;
using App.Core.Mail;
using App.Core.Library;
using App.UI.Localization;
using NodaTime;
using NodaTime.Text;
using System.Globalization;
using LibraryTabKind = App.Core.Library.LibraryTab;

namespace App.UI.Attachments;

public sealed record LibraryListRow(LibraryItem Item, string Title, string Secondary, string Sender, string Subject, long SourceCount);

public sealed record AttachmentGroup(string Sender, IReadOnlyList<AttachmentOccurrence> Items, long? MatchingCount = null)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Sender) ? Sender
        : Items.Select(i => i.SenderDisplayName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? Sender;
    public bool HasDisplayName => !string.Equals(DisplayName, Sender, StringComparison.Ordinal);
}
public sealed class AttachmentsViewModel(IAttachmentService service, App.Core.Accounts.IActiveAccountScope? activeAccount = null, ILibraryService? library = null) : INotifyPropertyChanged
{
    private IReadOnlyList<AttachmentOccurrence> rows = [];
    private AttachmentOccurrence? selected;
    private string search = "", sender = "", from = "", before = "", status = "StatusReady";
    private int offset, displayedOffset; private long total; private bool busy, grid, grouped;
    private byte[]? preview;
    private LibraryTabKind libraryTab = LibraryTabKind.Files;
    private LibraryKind? libraryKindFilter;
    private IReadOnlyList<LibraryItem> libraryItems = [];
    private IReadOnlyList<LibraryListRow> libraryRows = [];
    private IReadOnlyList<LibrarySource> librarySources = [];
    private LibraryItem? selectedLibraryItem;
    private LibrarySource? selectedLibrarySource;
    private string librarySearch = "", libraryDomain = "", librarySender = "", libraryMerchant = "", librarySince = "", libraryBefore = "", libraryMinimum = "", libraryMaximum = "", libraryYear = "", libraryCurrency = "";
    private bool showAllLinks, libraryBusy, librarySourcesExpanded, revealCode;
    private long? libraryMessageId;
    private long libraryTotal;
    private IReadOnlyDictionary<string, decimal> receiptTotals = new Dictionary<string, decimal>();
    private string libraryStatus = "LibraryNoItems";
    private int libraryOffset;
    private long? loadedLibraryAccount;
    public byte[]? Preview { get => preview; private set => Set(ref preview, value); }
    public LibraryTabKind SelectedLibraryTab { get => libraryTab; private set { if (Set(ref libraryTab, value)) { Changed(nameof(IsFilesTab)); Changed(nameof(IsLibraryTab)); Changed(nameof(IsLinksTab)); Changed(nameof(IsCodesTab)); Changed(nameof(IsReceiptsTab)); Changed(nameof(LibraryTabLabel)); Changed(nameof(CanExportReceipts)); } } }
    public bool IsFilesTab => SelectedLibraryTab == LibraryTabKind.Files;
    public bool IsLibraryTab => !IsFilesTab;
    public bool IsLinksTab => SelectedLibraryTab == LibraryTabKind.Links;
    public bool IsCodesTab => SelectedLibraryTab == LibraryTabKind.CodesAndBookings;
    public bool IsReceiptsTab => SelectedLibraryTab == LibraryTabKind.Receipts;
    public bool IsBooking => SelectedLibraryItem?.Kind == LibraryKind.Booking;
    public bool IsCodeLikelyExpired => SelectedLibraryItem?.Kind == LibraryKind.Code && SelectedLibraryItem.Source.Received is { } received && NodaTime.SystemClock.Instance.GetCurrentInstant() - received >= Duration.FromMinutes(10);
    public bool CanExportReceipts => IsReceiptsTab && !IsLibraryBusy;
    public string LibraryTabLabel => SelectedLibraryTab switch { LibraryTabKind.Files => ResourceLocalizationService.Shared.GetString("LibraryFiles"), LibraryTabKind.Links => ResourceLocalizationService.Shared.GetString("LibraryLinks"), LibraryTabKind.CodesAndBookings => ResourceLocalizationService.Shared.GetString("LibraryCodesBookings"), _ => ResourceLocalizationService.Shared.GetString("LibraryReceipts") };
    public LibraryKind? LibraryKindFilter { get => libraryKindFilter; set => Set(ref libraryKindFilter, value); }
    public IReadOnlyList<LibraryItem> LibraryItems { get => libraryItems; private set { Set(ref libraryItems, value); Changed(nameof(IsLibraryEmpty)); Changed(nameof(LibraryPageSummary)); Changed(nameof(SelectedLibraryRow)); } }
    public IReadOnlyList<LibraryListRow> LibraryRows { get => libraryRows; private set => Set(ref libraryRows, value); }
    public LibraryListRow? SelectedLibraryRow { get => LibraryRows.FirstOrDefault(row => row.Item.Id == SelectedLibraryItem?.Id); set => SelectedLibraryItem = value?.Item; }
    public IReadOnlyList<LibrarySource> LibrarySources { get => librarySources; private set => Set(ref librarySources, value); }
    public LibraryItem? SelectedLibraryItem { get => selectedLibraryItem; set { if (Set(ref selectedLibraryItem, value)) { LibrarySourcesExpanded = false; revealCode = false; Changed(nameof(SelectedLibraryRow)); Changed(nameof(LibraryDisplayTitle)); Changed(nameof(LibraryDisplayValue)); Changed(nameof(LibraryActionUrl)); Changed(nameof(CanCopyLibraryValue)); Changed(nameof(CanOpenLibraryValue)); Changed(nameof(LibraryNeedsReview)); Changed(nameof(IsCodeRevealed)); Changed(nameof(DisplayedCode)); Changed(nameof(CanRevealCode)); Changed(nameof(CanHideCode)); Changed(nameof(IsBooking)); Changed(nameof(IsCodeLikelyExpired)); Changed(nameof(ReceiptEditMerchant)); Changed(nameof(ReceiptEditDate)); Changed(nameof(ReceiptEditAmount)); Changed(nameof(ReceiptEditCurrency)); Changed(nameof(ReceiptEditNumber)); _ = LoadLibrarySourcesAsync(value); } } }
    public LibrarySource? SelectedLibrarySource { get => selectedLibrarySource; set => Set(ref selectedLibrarySource, value); }
    public string LibrarySearch { get => librarySearch; set => Set(ref librarySearch, value); }
    public string LibraryDomain { get => libraryDomain; set => Set(ref libraryDomain, value); }
    public string LibrarySender { get => librarySender; set => Set(ref librarySender, value); }
    public string LibraryMerchant { get => libraryMerchant; set => Set(ref libraryMerchant, value); }
    public string LibrarySince { get => librarySince; set => Set(ref librarySince, value); }
    public string LibraryBefore { get => libraryBefore; set => Set(ref libraryBefore, value); }
    public string LibraryMinimum { get => libraryMinimum; set => Set(ref libraryMinimum, value); }
    public string LibraryMaximum { get => libraryMaximum; set => Set(ref libraryMaximum, value); }
    public string LibraryYear { get => libraryYear; set => Set(ref libraryYear, value); }
    public string LibraryCurrency { get => libraryCurrency; set => Set(ref libraryCurrency, value); }
    public string ReceiptEditMerchant { get => SelectedLibraryItem?.Payload.Provider ?? ""; set => UpdateSelectedReceipt(p => p with { Provider = value }); }
    public string ReceiptEditDate { get => SelectedLibraryItem?.Payload.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? ""; set => UpdateSelectedReceipt(p => { if (string.IsNullOrWhiteSpace(value)) return p with { Date = null }; var parsed = LocalDatePattern.Iso.Parse(value); return parsed.Success ? p with { Date = parsed.Value } : throw new FormatException(); }); }
    public string ReceiptEditAmount { get => SelectedLibraryItem?.Payload.Amount?.ToString(CultureInfo.InvariantCulture) ?? ""; set => UpdateSelectedReceipt(p => { if (string.IsNullOrWhiteSpace(value)) return p with { Amount = null }; return decimal.TryParse(value, NumberStyles.Number, CultureInfo.CurrentCulture, out var amount) && amount >= 0 ? p with { Amount = amount } : throw new FormatException(); }); }
    public string ReceiptEditCurrency { get => SelectedLibraryItem?.Payload.Currency ?? ""; set => UpdateSelectedReceipt(p => p with { Currency = string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant() }); }
    public string ReceiptEditNumber { get => SelectedLibraryItem?.Payload.Identifier ?? ""; set => UpdateSelectedReceipt(p => p with { Identifier = value }); }
    public bool ShowAllLinks { get => showAllLinks; set => Set(ref showAllLinks, value); }
    public bool IsLibraryBusy { get => libraryBusy; private set { if (Set(ref libraryBusy, value)) { Changed(nameof(IsLibraryEmpty)); Changed(nameof(CanLibraryNext)); Changed(nameof(CanLibraryPrevious)); } } }
    public long LibraryTotal { get => libraryTotal; private set => Set(ref libraryTotal, value); }
    public IReadOnlyDictionary<string, decimal> ReceiptTotals { get => receiptTotals; private set { Set(ref receiptTotals, value); Changed(nameof(ReceiptTotalsText)); } }
    public string LibraryStatus => ResourceLocalizationService.Shared.GetString(libraryStatus);
    public bool IsLibraryEmpty => !IsLibraryBusy && LibraryItems.Count == 0;
    public bool IsLibraryNoAccount => library is not null && library.AccountId is null && IsLibraryTab;
    public bool CanLibraryNext => !IsLibraryBusy && libraryOffset + LibraryItems.Count < LibraryTotal;
    public bool CanLibraryPrevious => !IsLibraryBusy && libraryOffset > 0;
    public string LibraryPageSummary => ResourceLocalizationService.Shared.Format("LibraryPageSummary", Math.Min(libraryOffset + 1, LibraryTotal), Math.Min(libraryOffset + LibraryItems.Count, LibraryTotal), LibraryTotal);
    public string ReceiptTotalsText => ReceiptTotals.Count == 0 ? ResourceLocalizationService.Shared.GetString("LibraryNoTotals") : string.Join(" · ", ReceiptTotals.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key} {pair.Value.ToString("0.00", CultureInfo.CurrentCulture)}"));
    public string LibraryDisplayTitle => SelectedLibraryItem is not { } item ? ResourceLocalizationService.Shared.GetString("LibraryItem") : item.Kind switch { LibraryKind.Link => item.Payload.Title ?? item.Payload.Domain ?? ResourceLocalizationService.Shared.GetString("LibraryLink"), LibraryKind.Code => ResourceLocalizationService.Shared.GetString("LibraryVerification"), LibraryKind.Tracking => item.Payload.Provider ?? ResourceLocalizationService.Shared.GetString("LibraryShipping"), LibraryKind.Booking => item.Payload.Provider ?? item.Payload.Category ?? ResourceLocalizationService.Shared.GetString("LibraryBookings"), _ => item.Payload.Provider ?? ResourceLocalizationService.Shared.GetString("LibraryReceipt") };
    public string LibraryDisplayValue => SelectedLibraryItem?.Kind == LibraryKind.Code && !revealCode ? "••••••" : SelectedLibraryItem?.Payload.Value ?? SelectedLibraryItem?.Payload.Identifier ?? SelectedLibraryItem?.Payload.Url ?? "";
    public string? LibraryActionUrl => SelectedLibraryItem?.Payload.Url;
    public bool CanCopyLibraryValue => SelectedLibraryItem is { } item && !string.IsNullOrWhiteSpace(item.Payload.Value ?? item.Payload.Identifier ?? item.Payload.Url);
    public bool CanOpenLibraryValue => SelectedLibraryItem?.Payload.Url is { Length: > 0 } url && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
    public bool LibraryNeedsReview => SelectedLibraryItem is { } item && (item.Payload.NeedsReview || item.Payload.AmountUncertain || item.SourceChanged);
    public bool IsCodeRevealed => revealCode;
    public string DisplayedCode => SelectedLibraryItem?.Kind != LibraryKind.Code ? "" : revealCode ? SelectedLibraryItem.Payload.Value ?? "" : "••••••";
    public bool CanRevealCode => SelectedLibraryItem?.Kind == LibraryKind.Code && !revealCode;
    public bool CanHideCode => SelectedLibraryItem?.Kind == LibraryKind.Code && revealCode;
    public bool LibrarySourcesExpanded { get => librarySourcesExpanded; set => Set(ref librarySourcesExpanded, value); }
    public event Func<LibrarySource, Task>? GoToLibrarySource;
    public async Task ChangeLibraryTabAsync(LibraryTabKind tab)
    {
        if (SelectedLibraryTab == tab) return;
        SelectedLibraryTab = tab; libraryOffset = 0; LibraryKindFilter = null; SelectedLibraryItem = null;
        if (tab != LibraryTabKind.Files) await LoadLibraryAsync();
    }
    public async Task ShowLibraryMessageAsync(long messageId, LibraryTabKind tab = LibraryTabKind.CodesAndBookings)
    {
        libraryMessageId = messageId; SelectedLibraryTab = tab; libraryOffset = 0; LibraryKindFilter = tab == LibraryTabKind.CodesAndBookings ? LibraryKind.Code : null; await LoadLibraryAsync();
    }
    public Task SetLibraryKindFilterAsync(LibraryKind? kind) { LibraryKindFilter = kind; libraryOffset = 0; return LoadLibraryAsync(); }
    public async Task ApplyLibraryFiltersAsync() { libraryOffset = 0; await LoadLibraryAsync(); }
    public Task NextLibraryPageAsync() { if (!CanLibraryNext) return Task.CompletedTask; libraryOffset += 100; return LoadLibraryAsync(); }
    public Task PreviousLibraryPageAsync() { if (!CanLibraryPrevious) return Task.CompletedTask; libraryOffset = Math.Max(0, libraryOffset - 100); return LoadLibraryAsync(); }
    public async Task LoadLibraryAsync()
    {
        if (library is null || IsFilesTab || IsLibraryBusy) return;
        var account = library.AccountId;
        if (loadedLibraryAccount != account) { LibraryItems = []; LibraryRows = []; LibrarySources = []; SelectedLibraryItem = null; LibraryTotal = 0; ReceiptTotals = new Dictionary<string, decimal>(); loadedLibraryAccount = account; }
        if (account is null) { libraryStatus = "LibraryNoAccount"; Changed(nameof(LibraryStatus)); Changed(nameof(IsLibraryNoAccount)); return; }
        IsLibraryBusy = true; libraryStatus = "StatusLoading"; Changed(nameof(LibraryStatus)); Changed(nameof(IsLibraryNoAccount));
        try
        {
            var page = await library.QueryAsync(BuildLibraryQuery());
            if (account != library.AccountId) return;
            LibraryItems = page.Items;
            LibraryRows = page.Items.GroupBy(item => item.GroupKey, StringComparer.Ordinal).Select(group => CreateLibraryRow(group.OrderByDescending(item => item.Source.Received).First())).ToArray();
            LibraryTotal = page.Total; ReceiptTotals = page.Totals;
            SelectedLibraryItem = page.Items.FirstOrDefault(item => item.Id == SelectedLibraryItem?.Id) ?? page.Items.FirstOrDefault();
            libraryStatus = page.LimitedMessages > 0 ? "LibraryLimited" : page.EligibleMessages > page.ProcessedMessages ? "LibraryPending" : "StatusReady";
        }
        catch (FormatException) { libraryStatus = "LibraryInvalidFilters"; }
        catch { libraryStatus = "StatusError"; }
        finally { IsLibraryBusy = false; Changed(nameof(LibraryStatus)); Changed(nameof(LibraryPageSummary)); }
    }
    public void InvalidateLibraryAccount() { loadedLibraryAccount = null; LibraryItems = []; LibraryRows = []; LibrarySources = []; SelectedLibraryItem = null; LibraryTotal = 0; ReceiptTotals = new Dictionary<string, decimal>(); libraryStatus = library?.AccountId is null ? "LibraryNoAccount" : "LibraryPending"; Changed(nameof(LibraryStatus)); Changed(nameof(IsLibraryNoAccount)); }
    private static LocalDate? ParseLibraryDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var parsed = LocalDatePattern.Iso.Parse(value.Trim()); return parsed.Success ? parsed.Value : throw new FormatException();
    }
    private static decimal? ParseLibraryAmount(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return decimal.TryParse(value, NumberStyles.Number, CultureInfo.CurrentCulture, out var parsed) && parsed >= 0 ? parsed : throw new FormatException();
    }
    private static LibraryListRow CreateLibraryRow(LibraryItem item)
    {
        var strings = ResourceLocalizationService.Shared; var payload = item.Payload;
        var title = item.Kind switch { LibraryKind.Link => payload.Title ?? payload.Domain ?? strings.GetString("LibraryLink"), LibraryKind.Code => strings.GetString("LibraryVerification"), LibraryKind.Tracking => payload.Provider ?? strings.GetString("LibraryShipping"), LibraryKind.Booking => payload.Provider ?? payload.Category ?? strings.GetString("LibraryBookings"), _ => payload.Provider ?? strings.GetString("LibraryReceipt") };
        var secondary = item.Kind switch { LibraryKind.Link => payload.Domain ?? payload.Url ?? "", LibraryKind.Code => item.Source.Subject ?? "", LibraryKind.Tracking => payload.Identifier ?? payload.Value ?? "", LibraryKind.Booking => payload.Category ?? payload.Place ?? "", _ => payload.Date?.ToString() ?? "" };
        return new(item, title, secondary, item.Source.Sender ?? strings.GetString("AttachmentUnknownSender"), item.Source.Subject ?? "", item.SourceCount);
    }
    public LibraryQuery BuildLibraryQuery()
    {
        var since = ParseLibraryDate(LibrarySince); var before = ParseLibraryDate(LibraryBefore);
        int? year = string.IsNullOrWhiteSpace(LibraryYear) ? null : int.TryParse(LibraryYear, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedYear) && parsedYear is >= 1900 and <= 9998 ? parsedYear : throw new FormatException();
        return new(SelectedLibraryTab, LibrarySearch.Trim(), LibraryDomain.Trim(), LibrarySender.Trim(), since, before, year, ParseLibraryAmount(LibraryMinimum), ParseLibraryAmount(LibraryMaximum), LibraryCurrency.Trim(), ShowAllLinks, libraryOffset, 100, libraryMessageId, LibraryKindFilter, LibraryMerchant.Trim());
    }
    public Task<byte[]> ExportReceiptsAsync(CancellationToken token = default)
    {
        if (library is null) throw new InvalidOperationException();
        return library.ExportReceiptsAsync(BuildLibraryQuery(), [ResourceLocalizationService.Shared.GetString("LibraryMerchant"), ResourceLocalizationService.Shared.GetString("LibraryDate"), ResourceLocalizationService.Shared.GetString("LibraryAmount"), ResourceLocalizationService.Shared.GetString("LibraryCurrency"), ResourceLocalizationService.Shared.GetString("LibraryOrderNumber")], token);
    }
    private void UpdateSelectedReceipt(Func<LibraryPayload, LibraryPayload> update)
    {
        if (SelectedLibraryItem?.Kind != LibraryKind.Receipt) return;
        try { SelectedLibraryItem = SelectedLibraryItem with { Payload = update(SelectedLibraryItem.Payload) }; Changed(nameof(ReceiptEditMerchant)); Changed(nameof(ReceiptEditDate)); Changed(nameof(ReceiptEditAmount)); Changed(nameof(ReceiptEditCurrency)); Changed(nameof(ReceiptEditNumber)); }
        catch (FormatException) { libraryStatus = "LibraryInvalidFilters"; Changed(nameof(LibraryStatus)); }
        catch (ArgumentOutOfRangeException) { libraryStatus = "LibraryInvalidFilters"; Changed(nameof(LibraryStatus)); }
        catch (OverflowException) { libraryStatus = "LibraryInvalidFilters"; Changed(nameof(LibraryStatus)); }
    }
    public async Task SaveReceiptEditsAsync()
    {
        if (library is null || SelectedLibraryItem is not { Kind: LibraryKind.Receipt } item || IsLibraryBusy) return;
        IsLibraryBusy = true;
        try { await library.ReviewAsync(item.Id, item.Payload with { NeedsReview = false, AmountUncertain = false }); libraryStatus = "LibraryItemReviewed"; await LoadLibraryAsyncAfterAction(); }
        catch { libraryStatus = "StatusError"; Changed(nameof(LibraryStatus)); }
        finally { IsLibraryBusy = false; Changed(nameof(LibraryStatus)); }
    }
    private async Task LoadLibrarySourcesAsync(LibraryItem? item)
    {
        LibrarySources = []; if (item is null || library is null) return;
        var account = library.AccountId;
        try { var sources = await library.FindSourcesAsync(item.Id); if (account == library.AccountId && SelectedLibraryItem?.Id == item.Id) LibrarySources = sources; }
        catch { LibrarySources = []; }
    }
    public void ToggleCodeReveal() { if (SelectedLibraryItem?.Kind != LibraryKind.Code) return; revealCode = !revealCode; Changed(nameof(IsCodeRevealed)); Changed(nameof(CanRevealCode)); Changed(nameof(CanHideCode)); Changed(nameof(DisplayedCode)); Changed(nameof(LibraryDisplayValue)); }
    public void ToggleLibrarySources() { LibrarySourcesExpanded = !LibrarySourcesExpanded; }
    public void SetLibraryStatus(string key) { libraryStatus = key; Changed(nameof(LibraryStatus)); }
    public async Task ReviewLibraryItemAsync()
    {
        if (library is null || SelectedLibraryItem is not { } item || IsLibraryBusy) return;
        IsLibraryBusy = true;
        try { await library.ReviewAsync(item.Id, item.Payload with { NeedsReview = false, AmountUncertain = false }); libraryStatus = "LibraryItemReviewed"; await LoadLibraryAsyncAfterAction(); }
        catch { libraryStatus = "StatusError"; }
        finally { IsLibraryBusy = false; Changed(nameof(LibraryStatus)); }
    }
    public async Task DismissLibraryItemAsync()
    {
        if (library is null || SelectedLibraryItem is not { } item || IsLibraryBusy) return;
        IsLibraryBusy = true;
        try { await library.DismissAsync(item.Id); libraryStatus = "LibraryItemDismissed"; await LoadLibraryAsyncAfterAction(); }
        catch { libraryStatus = "StatusError"; }
        finally { IsLibraryBusy = false; Changed(nameof(LibraryStatus)); }
    }
    private async Task LoadLibraryAsyncAfterAction() { IsLibraryBusy = false; await LoadLibraryAsync(); }
    public Task GoToLibrarySourceAsync(LibrarySource? source = null)
    {
        source ??= SelectedLibrarySource ?? SelectedLibraryItem?.Source;
        return source is not null && GoToLibrarySource is { } go ? go(source) : Task.CompletedTask;
    }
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
    public void RefreshCulture() { Changed(nameof(Status)); Changed(nameof(Count)); Changed(nameof(PageSummary)); Changed(nameof(LibraryTabLabel)); Changed(nameof(LibraryStatus)); Changed(nameof(LibraryPageSummary)); Changed(nameof(ReceiptTotalsText)); }
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null) { if (EqualityComparer<T>.Default.Equals(field, value)) return false; field = value; Changed(name); return true; }
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}
