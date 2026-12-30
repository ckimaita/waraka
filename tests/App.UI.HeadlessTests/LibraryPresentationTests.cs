using App.Core.Calendar;
using App.Core.Library;
using App.Core.Mail;
using App.UI.Attachments;
using NodaTime;

namespace App.UI.HeadlessTests;

public sealed class LibraryPresentationTests
{
    [Fact]
    public async Task LibraryTabsQueryTheSelectedKindAndNeverRenderCodesInListRows()
    {
        var library = new FakeLibrary();
        var secret = Item(10, LibraryKind.Code, "483921", "Your verification email", sourceCount: 2);
        library.Page = new([secret], 1, new Dictionary<string, decimal>());
        var model = new AttachmentsViewModel(new EmptyFiles(), library: library);

        await model.ChangeLibraryTabAsync(LibraryTab.CodesAndBookings);

        Assert.True(model.IsCodesTab);
        Assert.Null(library.LastQuery?.Kind);
        Assert.Equal("••••••", model.LibraryDisplayValue);
        Assert.DoesNotContain("483921", model.LibraryRows.Single().Title);
        Assert.DoesNotContain("483921", model.LibraryRows.Single().Secondary);
        Assert.Equal(2, model.LibraryRows.Single().SourceCount);
        await model.SetLibraryKindFilterAsync(LibraryKind.Code);
        Assert.Equal(LibraryKind.Code, library.LastQuery?.Kind);

        model.ToggleCodeReveal();
        Assert.Equal("483921", model.LibraryDisplayValue);
        model.SelectedLibraryItem = null;
        Assert.False(model.CanRevealCode);
    }

    [Fact]
    public async Task LinkFiltersAndSourceActionsStayAccountScoped()
    {
        var library = new FakeLibrary();
        library.Page = new([Item(20, LibraryKind.Link, "https://example.test/path", "Order details", 1)], 1, new Dictionary<string, decimal>());
        var model = new AttachmentsViewModel(new EmptyFiles(), library: library) { LibraryDomain = "example.test", ShowAllLinks = true };
        LibrarySource? opened = null; model.GoToLibrarySource += source => { opened = source; return Task.CompletedTask; };

        await model.ChangeLibraryTabAsync(LibraryTab.Links);
        await model.GoToLibrarySourceAsync();

        Assert.Equal("example.test", library.LastQuery?.Domain);
        Assert.True(library.LastQuery?.ShowAll);
        Assert.Equal(1, model.LibraryItems.Count);
        Assert.Equal(1, library.LastSourcesAccount);
        Assert.Equal(21L, opened?.MessageId);
        Assert.Equal(31L, opened?.FolderId);
    }

    [Fact]
    public async Task ReceiptFiltersAndReviewDismissActionsReachTheLibraryService()
    {
        var library = new FakeLibrary();
        var receipt = Item(30, LibraryKind.Receipt, "Order 42", "Shop", 1) with { Payload = new(Provider: "Shop", Amount: 12.34m, Currency: "USD", AmountUncertain: true, NeedsReview: true) };
        library.Page = new([receipt], 1, new Dictionary<string, decimal> { ["USD"] = 12.34m });
        var model = new AttachmentsViewModel(new EmptyFiles(), library: library) { LibraryYear = "2026", LibraryMinimum = "10.00", LibraryCurrency = "USD" };

        await model.ChangeLibraryTabAsync(LibraryTab.Receipts);
        await model.ReviewLibraryItemAsync();
        Assert.NotNull(library.ReviewedPayload);
        Assert.False(library.ReviewedPayload!.AmountUncertain);
        await model.DismissLibraryItemAsync();
        Assert.Equal(30, library.DismissedId);
        Assert.Equal(2026, library.LastQuery?.Year);
        Assert.Equal(10m, library.LastQuery?.MinimumAmount);
        Assert.Equal("USD", library.LastQuery?.Currency);
    }

    [Fact]
    public async Task LibraryWithoutAnAccountShowsGuidanceAndDoesNotQuery()
    {
        var library = new FakeLibrary { SelectedAccountId = null, Page = new([Item(99, LibraryKind.Link, "https://stale.test", "Stale", 1)], 1, new Dictionary<string, decimal>()) };
        var model = new AttachmentsViewModel(new EmptyFiles(), library: library);

        await model.ChangeLibraryTabAsync(LibraryTab.Links);

        Assert.True(model.IsLibraryNoAccount);
        Assert.Empty(model.LibraryItems);
        Assert.Equal("Select an account to see its Library. Only locally stored message bodies are processed; Library queries never download message bodies.", model.LibraryStatus);
        Assert.Null(library.LastQuery);
    }

    [Fact]
    public async Task AccountInvalidationClearsPreviouslyDisplayedLibraryItems()
    {
        var library = new FakeLibrary { Page = new([Item(100, LibraryKind.Link, "https://one.test", "One", 1)], 1, new Dictionary<string, decimal>()) };
        var model = new AttachmentsViewModel(new EmptyFiles(), library: library);
        await model.ChangeLibraryTabAsync(LibraryTab.Links);

        library.SelectedAccountId = null;
        model.InvalidateLibraryAccount();

        Assert.Empty(model.LibraryItems);
        Assert.Empty(model.LibraryRows);
        Assert.True(model.IsLibraryNoAccount);
    }

    private static LibraryItem Item(long id, LibraryKind kind, string value, string subject, long sourceCount) => new(
        id, kind, new(Title: kind == LibraryKind.Code ? null : subject, Value: value, Url: kind == LibraryKind.Link ? value : null, Domain: kind == LibraryKind.Link ? "example.test" : null),
        .9, new("text", 0, value.Length), ExtractionSourceKind.Generic,
        new(1, 21, 31, "sender@example.test", "Sender", subject, Instant.FromUnixTimeSeconds(10), null), sourceCount, false, false, $"{kind}:{id}");

    private sealed class EmptyFiles : IAttachmentService
    {
        public Task<AttachmentPage> QueryAsync(AttachmentQuery query, CancellationToken token = default) => Task.FromResult(new AttachmentPage([], 0));
        public Task CopyToAsync(long id, Stream destination, CancellationToken token = default) => Task.CompletedTask;
    }

    private sealed class FakeLibrary : ILibraryService
    {
        public long? SelectedAccountId { get; set; } = 1;
        public long? AccountId => SelectedAccountId;
        public LibraryPage Page { get; set; } = new([], 0, new Dictionary<string, decimal>());
        public LibraryQuery? LastQuery { get; private set; }
        public long? LastSourcesAccount { get; private set; }
        public LibraryPayload? ReviewedPayload { get; private set; }
        public long? DismissedId { get; private set; }
        public Task<LibraryPage> QueryAsync(LibraryQuery query, CancellationToken token = default) { LastQuery = query; return Task.FromResult(Page); }
        public Task<LibraryItem?> FindAsync(long id, CancellationToken token = default) => Task.FromResult<LibraryItem?>(Page.Items.FirstOrDefault(item => item.Id == id));
        public Task<IReadOnlyList<LibrarySource>> FindSourcesAsync(long itemId, CancellationToken token = default) { LastSourcesAccount = AccountId; return Task.FromResult<IReadOnlyList<LibrarySource>>(Page.Items.Where(item => item.Id == itemId).Select(item => item.Source).ToArray()); }
        public Task DismissAsync(long id, CancellationToken token = default) { DismissedId = id; Page = new([], 0, new Dictionary<string, decimal>()); return Task.CompletedTask; }
        public Task ReviewAsync(long id, LibraryPayload payload, CancellationToken token = default) { ReviewedPayload = payload; return Task.CompletedTask; }
        public Task<LibraryPreferences> PreferencesAsync(CancellationToken token = default) => Task.FromResult(new LibraryPreferences());
        public Task SavePreferencesAsync(LibraryPreferences preferences, CancellationToken token = default) => Task.CompletedTask;
        public Task<byte[]> ExportReceiptsAsync(LibraryQuery query, IReadOnlyList<string> headers, CancellationToken token = default) => Task.FromResult(Array.Empty<byte>());
        public Task<long> AddBookingAsync(long id, long calendarId, CalendarEventDraft draft, CancellationToken token = default) => Task.FromResult(1L);
    }
}
