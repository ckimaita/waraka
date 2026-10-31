using App.Core.Mail;
using App.Core.Time;
using App.UI.Mail;

namespace App.UI.HeadlessTests;

public sealed class MessageNavigationTests
{
    [Fact]
    public async Task FolderRefreshPreservesSelectionAndUpdatesUnreadAfterAction()
    {
        var service = new Mail(); var model = new ReadMailViewModel(service, new SystemAppClock(), actions: new Actions(service));
        await model.OpenMessageAsync("inbox", "1");
        model.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(model.Folders)) model.SelectedFolder = null; };
        await model.ApplyActionAsync(MailAction.MarkRead);
        Assert.Equal("inbox", model.SelectedFolder?.Id);
        Assert.Equal(0, model.SelectedFolder?.UnreadCount);
        Assert.False(model.IsMessageListEmpty);
    }
    private sealed class Actions(Mail service) : IMailActionService
    {
        public Task ApplyAsync(IReadOnlyList<string> ids, MailAction action, string? destinationFolderId = null, CancellationToken token = default)
        { service.Unread = 0; return Task.CompletedTask; }
    }
    [Fact]
    public async Task AppliedFiltersCarryIntoPagingAndInvalidDatesPreservePreviousQuery()
    {
        var service = new Mail(); var model = new ReadMailViewModel(service, new SystemAppClock());
        await model.OpenMessageAsync("inbox", "1");
        model.SortIndex = (int)MailSort.Size; model.SenderFilter = "sender"; model.HasAttachmentFilter = true;
        model.FromDateFilter = "2026-10-01"; model.ThroughDateFilter = "2026-10-30";
        await model.ApplyFiltersAsync();
        Assert.Equal(MailSort.Size, service.LastRequest?.Query?.Sort);
        Assert.Equal("sender", service.LastRequest?.Query?.Sender);
        var query = service.LastRequest!.Query;
        await model.LoadMoreAsync(); Assert.Equal(query, service.LastRequest?.Query);
        model.FromDateFilter = "2026-02-30"; await model.ApplyFiltersAsync();
        Assert.NotEmpty(model.FilterStatus); Assert.Equal(query, service.LastRequest?.Query);
    }
    [Fact]
    public async Task GoToEmailFindsMessageOutsideInitialPageWithoutSkippingNextPage()
    {
        var service = new Mail(); var model = new ReadMailViewModel(service, new SystemAppClock());
        await model.OpenMessageAsync("inbox", "999");
        Assert.Equal("999", model.SelectedMessage?.Id); Assert.Equal("inbox", model.SelectedFolder?.Id); Assert.Equal("999", model.SelectedMessageBody?.Id);
        await model.LoadMoreAsync(); Assert.Equal("50", service.LastCursor); Assert.Contains(model.Messages, m => m.Id == "51"); Assert.Equal(101, model.Messages.Count);
    }
    private sealed class Mail : IReadMailService
    {
        public int Unread = 3;
        public string? LastCursor;
        public MailWindowRequest? LastRequest;
        private static MailMessage Message(int id) => new(id.ToString(), "inbox", null, "subject", "sender@example.test", null, 1, new HashSet<string>(), false, null);
        public Task<IReadOnlyList<MailFolder>> LoadFoldersAsync(CancellationToken token = default) => Task.FromResult<IReadOnlyList<MailFolder>>([new("inbox", "Inbox", "inbox", true, Unread)]);
        public Task<IReadOnlyList<MailMessage>> LoadWindowAsync(MailWindowRequest request, CancellationToken token = default)
        { LastRequest = request; LastCursor = request.Cursor; var offset = int.TryParse(request.Cursor, out var value) ? value : 0; return Task.FromResult<IReadOnlyList<MailMessage>>(Enumerable.Range(offset + 1, 50).Select(Message).ToArray()); }
        public Task<MailMessageBody> LoadBodyAsync(string id, bool allowRemoteContent = false, CancellationToken token = default) => Task.FromResult(new MailMessageBody(id, "body", null, []));
        public Task<MailMessage?> FindMessageAsync(string id, CancellationToken token = default) => Task.FromResult<MailMessage?>(Message(int.Parse(id)));
        public Task<IReadOnlyList<MailMessage>> SearchAsync(string query, int limit = 100, CancellationToken token = default) => Task.FromResult<IReadOnlyList<MailMessage>>([]);
    }
}
