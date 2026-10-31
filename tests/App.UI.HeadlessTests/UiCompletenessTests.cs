using System.Globalization;
using App.Core.Mail;
using App.UI.Attachments;
using App.UI.Localization;
using App.UI.Presentation;
using App.UI.Shell;
using App.UI.Mail;
using App.Core.Time;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NodaTime;

namespace App.UI.HeadlessTests;

public sealed class UiCompletenessTests
{
    [Fact]
    public async Task MessageAttachmentScopeWaitsForAnActiveQueryAndClearsUnrelatedFilters()
    {
        var completion = new TaskCompletionSource<AttachmentPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new PagedFiles { Pending = completion };
        var model = new AttachmentsViewModel(service) { Images = true, Sender = "old@example.test", Search = "old search", DirectionIndex = 2 };
        var first = model.LoadAsync(); var scoped = model.ShowMessageAsync("42");
        Assert.False(scoped.IsCompleted);
        service.Pending = null; completion.SetResult(new([], 0)); await first; await scoped;
        var query = service.Queries.Last(); Assert.Equal("42", query.MessageId);
        Assert.Empty(query.Search); Assert.Null(query.Sender); Assert.Null(query.Direction); Assert.Empty(query.Types!);
        await model.ClearMessageFilterAsync(); Assert.Null(service.Queries.Last().MessageId);
    }

    [Fact]
    public async Task AttachmentPagingKeepsDisplayedRangeOnFailureAndAnnouncesLoading()
    {
        var service = new PagedFiles(); var model = new AttachmentsViewModel(service);
        await model.LoadAsync(); var first = model.PageSummary;
        Assert.Equal(ResourceLocalizationService.Shared.Format("AttachmentPageRange", 1L, 100L, 105L), first);
        Assert.True(model.CanGoNext); Assert.False(model.CanGoPrevious);
        service.Fail = true; await model.NextAsync();
        Assert.Equal(first, model.PageSummary); Assert.False(model.CanGoPrevious); Assert.True(model.CanGoNext);
        Assert.Equal(ResourceLocalizationService.Shared.GetString("StatusError"), model.Status);
        service.Fail = false; await model.NextAsync();
        Assert.Equal(ResourceLocalizationService.Shared.Format("AttachmentPageRange", 101L, 105L, 105L), model.PageSummary);
        Assert.True(model.CanGoPrevious); Assert.False(model.CanGoNext);
        service.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var loading = model.LoadAsync(false);
        Assert.True(model.IsBusy); Assert.False(model.CanGoPrevious);
        Assert.Equal(ResourceLocalizationService.Shared.GetString("StatusLoading"), model.Status);
        service.Pending.SetResult(new([], 0)); await loading; Assert.True(model.IsEmpty);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FolderBadgesAreNamedAndRefreshWithoutClearingASelectedFolder(bool dark)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(async () =>
        {
            var service = new Mail(); var model = new ReadMailViewModel(service, new SystemAppClock());
            await model.LoadFoldersAsync();
            var view = new MailPlaceholderView { DataContext = model };
            var window = new Window { Content = view, Width = 1024, Height = 768, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            try
            {
                window.Show(); Dispatcher.UIThread.RunJobs();
                var badges = view.GetVisualDescendants().OfType<MetadataText>().Where(m => m.Kind == "unread").ToArray();
                Assert.Equal(2, badges.Length); Assert.Single(badges, m => m.IsEffectivelyVisible);
                Assert.Contains(badges, m => m.Text == "3" && AutomationProperties.GetName(m)!.Contains("3"));
                var folderList = view.GetVisualDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == ResourceLocalizationService.Shared.GetString("FolderList"));
                Assert.True(folderList.GetVisualDescendants().OfType<ListBoxItem>().First().Focus());
                window.KeyPress(Key.Down, Avalonia.Input.RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                window.KeyRelease(Key.Down, Avalonia.Input.RawInputModifiers.None, PhysicalKey.ArrowDown, null); Dispatcher.UIThread.RunJobs();
                var selected = model.SelectedFolder?.Id; Assert.NotNull(selected);
                service.Unread = 0; await model.LoadFoldersAsync(); Dispatcher.UIThread.RunJobs();
                Assert.Equal(selected, model.SelectedFolder?.Id);
                Assert.DoesNotContain(view.GetVisualDescendants().OfType<MetadataText>().Where(m => m.Kind == "unread"), m => m.IsEffectivelyVisible);
                Assert.All(folderList.GetVisualDescendants().OfType<ListBoxItem>(), item => Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(item))));
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }
    [Fact]
    public async Task MetadataRefreshesCultureAndExposesUnreadNameWithoutShowingZeroBadge()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(() =>
        {
            var strings = ResourceLocalizationService.Shared; var previous = strings.CurrentCulture;
            var badge = new MetadataText { Kind = "unread", Value = 0 };
            var size = new MetadataText { Kind = "size", Value = 1536L };
            var window = new Window { Content = new StackPanel { Children = { badge, size } } }; window.Show();
            try
            {
                strings.SetCulture(CultureInfo.GetCultureInfo("en-US")); Dispatcher.UIThread.RunJobs();
                Assert.False(badge.IsVisible); Assert.Equal("1.5 KiB", size.Text);
                badge.Value = 12; Dispatcher.UIThread.RunJobs(); Assert.True(badge.IsEffectivelyVisible);
                Assert.Contains("12", AutomationProperties.GetName(badge)); Assert.Contains("unread", AutomationProperties.GetName(badge));
                strings.SetCulture(CultureInfo.GetCultureInfo("fr")); Dispatcher.UIThread.RunJobs();
                Assert.Contains("1,5", size.Text); Assert.Contains("non lus", AutomationProperties.GetName(badge));
                badge.Value = 0; Assert.False(badge.IsVisible);
                Assert.Equal(strings.GetString("AttachmentSizeUnknown"), MetadataText.Format(null, "size"));
                Assert.Equal(strings.GetString("AttachmentDateUnknown"), MetadataText.Format(Instant.FromUnixTimeSeconds(0), "date"));
                var zone = DateTimeZoneProviders.Tzdb["Europe/Paris"];
                Assert.Contains("01:30", MetadataText.Format(Instant.FromUtc(2026, 3, 29, 0, 30), "date", zone));
                Assert.Contains("03:30", MetadataText.Format(Instant.FromUtc(2026, 3, 29, 1, 30), "date", zone));
            }
            finally { window.Close(); strings.SetCulture(previous); }
            return Task.FromResult(true);
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData("en-US", false)]
    [InlineData("fr", true)]
    [InlineData("sw", true)]
    [InlineData("qps-ploc", false)]
    [InlineData("ar", true)]
    public async Task GroupedAttachmentsShowHonestCountsAndCanBeSelectedByKeyboardAtMinimumSize(string culture, bool dark)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(async () =>
        {
            var strings = ResourceLocalizationService.Shared; var previous = strings.CurrentCulture;
            strings.SetCulture(CultureInfo.GetCultureInfo(culture));
            var model = new AttachmentsViewModel(new Files()); await model.ChangeViewAsync("sender");
            var unidentified = new AttachmentGroup("", model.Rows.Select(row => row with { Sender = null }).ToArray());
            Assert.False(unidentified.HasDisplayName);
            var view = new AttachmentsPlaceholderView { DataContext = model, FlowDirection = strings.CurrentCulture.TextInfo.IsRightToLeft ? Avalonia.Media.FlowDirection.RightToLeft : Avalonia.Media.FlowDirection.LeftToRight };
            var window = new Window { Content = view, Width = 1024, Height = 768, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            try
            {
                window.Show(); Dispatcher.UIThread.RunJobs();
                var group = Assert.Single(model.Groups); Assert.Equal(205, group.MatchingCount);
                var count = view.GetVisualDescendants().OfType<MetadataText>().Single(m => m.Kind == "group");
                Assert.Equal(strings.Format("AttachmentGroupCounts", 1, 205), count.Text);
                Assert.True(count.Bounds.Width > 0); Assert.True(count.IsEffectivelyVisible);
                var button = view.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "fixture.pdf");
                Assert.True(button.Focus()); window.KeyPress(Key.Enter, Avalonia.Input.RawInputModifiers.None, PhysicalKey.Enter, null); window.KeyRelease(Key.Enter, Avalonia.Input.RawInputModifiers.None, PhysicalKey.Enter, null); Dispatcher.UIThread.RunJobs();
                Assert.Equal(1, model.Selected?.Id);
                var dates = view.GetVisualDescendants().OfType<MetadataText>().Where(m => m.Kind == "date" && m.IsEffectivelyVisible).ToArray();
                Assert.NotEmpty(dates); Assert.All(dates, m => Assert.Contains("2026", m.Text));
                Assert.Contains(view.GetVisualDescendants().OfType<MetadataText>(), m => m.Kind == "initials" && m.Text == "FP");
            }
            finally { window.Close(); strings.SetCulture(previous); }
            return true;
        }, CancellationToken.None);
    }
    private sealed class Files : IAttachmentService
    {
        public Task<AttachmentPage> QueryAsync(AttachmentQuery query, CancellationToken token = default) => Task.FromResult(new AttachmentPage(
            [new(1, "1", "1", "fixture.pdf", "application/pdf", "pdf", 1536, "received", "first@example.test", "Fixture subject", Instant.FromUtc(2026, 10, 30, 12, 0), false, SenderMatchCount: 205, SenderGroupKey: "first@example.test", SenderDisplayName: "First Person")], 205));
        public Task CopyToAsync(long id, Stream destination, CancellationToken token = default) => throw new NotSupportedException();
    }
    private sealed class PagedFiles : IAttachmentService
    {
        public bool Fail;
        public List<AttachmentQuery> Queries { get; } = [];
        public TaskCompletionSource<AttachmentPage>? Pending;
        public Task<AttachmentPage> QueryAsync(AttachmentQuery query, CancellationToken token = default)
        {
            Queries.Add(query);
            if (Pending is not null) return Pending.Task;
            if (Fail) return Task.FromException<AttachmentPage>(new IOException("controlled fixture failure"));
            return Task.FromResult(new AttachmentPage(Enumerable.Range(query.Offset + 1, query.Offset == 0 ? 100 : 5)
                .Select(i => new AttachmentOccurrence(i, "1", "1", "fixture.pdf", "application/pdf", "pdf", 1536, "received", "first@example.test", "Fixture", Instant.FromUtc(2026, 10, 30, 12, 0), false)).ToArray(), 105));
        }
        public Task CopyToAsync(long id, Stream destination, CancellationToken token = default) => throw new NotSupportedException();
    }
    private sealed class Mail : IReadMailService
    {
        public int Unread = 3;
        public Task<IReadOnlyList<MailFolder>> LoadFoldersAsync(CancellationToken token = default) => Task.FromResult<IReadOnlyList<MailFolder>>([new("inbox", "Inbox", "inbox", true, Unread), new("projects", "Projects", null, true)]);
        public Task<IReadOnlyList<MailMessage>> LoadWindowAsync(MailWindowRequest request, CancellationToken token = default) => Task.FromResult<IReadOnlyList<MailMessage>>([]);
        public Task<MailMessageBody> LoadBodyAsync(string id, bool allowRemoteContent = false, CancellationToken token = default) => Task.FromResult(new MailMessageBody(id, "", null, []));
        public Task<IReadOnlyList<MailMessage>> SearchAsync(string query, int limit = 100, CancellationToken token = default) => Task.FromResult<IReadOnlyList<MailMessage>>([]);
    }
}
