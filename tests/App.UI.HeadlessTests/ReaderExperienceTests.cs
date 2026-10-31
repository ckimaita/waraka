using App.Core.Mail;
using App.Core.Time;
using App.UI.Localization;
using App.UI.Mail;
using App.UI.Presentation;
using App.UI.Shell;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NodaTime;

namespace App.UI.HeadlessTests;

public sealed class ReaderExperienceTests
{
    [Fact]
    public async Task HiddenReadersDoNotAutoReadAndMarkUnreadSurvivesBodyRefresh()
    {
        var service = new Mail(); var model = new ReadMailViewModel(service, new SystemAppClock(), actions: service) { IsReaderVisible = false };
        await model.LoadFoldersAsync(); await model.LoadBodyAsync(model.SelectedMessage?.Id, markRead: true);
        Assert.Empty(service.Actions); Assert.True(model.SelectedMessage!.IsUnread);
        model.IsReaderVisible = true; await model.LoadBodyAsync(model.SelectedMessage.Id, markRead: true);
        Assert.False(model.SelectedMessage!.IsUnread); Assert.Equal(1, model.Folders[0].UnreadCount);
        await model.ApplyActionAsync(MailAction.MarkUnread); await model.LoadBodyAsync(model.SelectedMessage.Id);
        Assert.True(model.SelectedMessage!.IsUnread); Assert.Equal(2, model.Folders[0].UnreadCount);
        service.FailActions = true; await model.LoadBodyAsync(model.SelectedMessage.Id, markRead: true);
        Assert.Equal("Body", model.SelectedMessageBody!.PlainText);
        Assert.Equal(ResourceLocalizationService.Shared.GetString("StatusError"), model.ActionStatus);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReaderShowsActionsSenderCardDatesAndCopiesTheActualIdentity(bool dark)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(async () =>
        {
            var service = new Mail(); var model = new ReadMailViewModel(service, new SystemAppClock(), actions: service);
            var view = new MailPlaceholderView { DataContext = model };
            var window = new Window { Content = view, Width = 1024, Height = 768, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            try
            {
                window.Show(); Dispatcher.UIThread.RunJobs();
                model.SelectedMessage = service.Rows[1];
                Dispatcher.UIThread.RunJobs();
                var buttons = view.GetVisualDescendants().OfType<Button>().ToArray();
                var reply = buttons.Single(b => Equals(b.Tag, "mail.reply"));
                foreach (var command in new[] { "mail.action.delete", "mail.action.archive", "mail.flag.toggle" })
                {
                    var button = buttons.Single(b => Equals(b.Tag, command));
                    Assert.Same(reply.Parent, button.Parent); Assert.True(button.IsEffectivelyVisible);
                }
                Assert.True(view.FindControl<Border>("SenderCard")!.IsEffectivelyVisible);
                Assert.Equal("Sender Name", model.SenderName); Assert.Equal("sender@example.test", model.SenderAddress);
                var metadata = view.GetVisualDescendants().OfType<MetadataText>().ToArray();
                Assert.Contains(metadata, m => m.Kind == "received-date" && m.Text!.Contains("2026") && m.Text.Contains("Received"));
                Assert.Contains(metadata, m => m.Kind == "message-date" && m.Text!.Contains("2026"));
                Assert.True(model.HasToRecipients); Assert.Contains("second@example.test", model.ToRecipients);
                Assert.True(model.HasCcRecipients); Assert.True(model.HasMessageAttachments);
                Assert.Contains(view.GetVisualDescendants().OfType<SelectableTextBlock>(), t => t.Text == "fixture.pdf");
                Assert.IsType<PathIcon>(buttons.Single(b => Equals(b.Tag, "mail.sender.copyaddress")).Content);
                var htmlView = view.GetVisualDescendants().OfType<MessageHtmlView>().Single();
                Assert.Equal(Avalonia.Media.Color.Parse(dark ? "#111B2E" : "#FFFFFF"), htmlView.DocumentBackground);
                Assert.Equal(Avalonia.Media.Color.Parse(dark ? "#E8EDF7" : "#172033"), htmlView.DocumentForeground);
                window.RequestedThemeVariant = dark ? ThemeVariant.Light : ThemeVariant.Dark; Dispatcher.UIThread.RunJobs();
                Assert.Equal(Avalonia.Media.Color.Parse(dark ? "#FFFFFF" : "#111B2E"), htmlView.DocumentBackground);
                Assert.Equal(Avalonia.Media.Color.Parse(dark ? "#4F46E5" : "#A5B4FC"), htmlView.DocumentLink);
                window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light; Dispatcher.UIThread.RunJobs();
                Assert.DoesNotContain(htmlView.GetVisualAncestors(), ancestor => ancestor is ScrollViewer);
                Assert.IsType<SelectableTextBlock>(htmlView.FindControl<TextBlock>("ContentText"));
                var date = view.GetVisualDescendants().OfType<MetadataText>().First(m => m.Kind == "compact-date");
                Assert.Equal(4, Grid.GetColumn(date)); Assert.True(date.FontSize < 12);
                var clipboard = window.Clipboard; Assert.NotNull(clipboard);
                await view.CopySenderAsync(true);
                Assert.Equal("Sender Name", await clipboard.TryGetTextAsync());
                await view.CopySenderAsync(false);
                Assert.Equal("sender@example.test", await clipboard.TryGetTextAsync());
                await model.ToggleFlagAsync(); Dispatcher.UIThread.RunJobs();
                Assert.Equal("second", model.SelectedMessage!.Id); Assert.True(model.SelectedMessage.IsFlagged);
                Assert.Equal(ResourceLocalizationService.Shared.GetString("MailUnstar"), model.FlagActionLabel);
                await model.ToggleFlagAsync(); Assert.False(model.SelectedMessage!.IsFlagged);
                Assert.Equal(new[] { MailAction.Flag, MailAction.Unflag }, service.Actions.Where(a => a is MailAction.Flag or MailAction.Unflag));
                await model.ApplyActionAsync(App.Core.Mail.MailAction.MarkRead);
                Assert.False(model.SelectedMessage!.IsUnread); Assert.Equal(0, model.Folders[0].UnreadCount);
                await model.ApplyActionAsync(App.Core.Mail.MailAction.MarkUnread);
                Assert.True(model.SelectedMessage!.IsUnread); Assert.Equal(1, model.Folders[0].UnreadCount);
                Dispatcher.UIThread.RunJobs();
                Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Second" && t.FontWeight == Avalonia.Media.FontWeight.Bold);
                model.SelectedMessage = service.Rows[0];
                Assert.False(model.CanCopySenderName); Assert.False(model.CanCopySenderAddress);
                Assert.Equal(ResourceLocalizationService.Shared.GetString("MailReceivedUnknown"), MetadataText.Format(null, "received-date"));
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    }

    private sealed class Mail : IReadMailService, IMailActionService
    {
        public MailMessage[] Rows = [new("first", "inbox", null, "First", null, null, null, new HashSet<string>(), false, null),
            new("second", "inbox", null, "Second", "sender@example.test", Instant.FromUtc(2026, 10, 30, 12, 0), null, new HashSet<string>(), false, null, "Sender Name", Instant.FromUtc(2026, 10, 30, 12, 5))];
        public bool FailActions;
        public List<MailAction> Actions { get; } = [];
        public Task<IReadOnlyList<MailFolder>> LoadFoldersAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MailFolder>>([new("inbox", "Inbox", "inbox", true, Rows.Count(row => row.IsUnread))]);
        public Task<IReadOnlyList<MailMessage>> LoadWindowAsync(MailWindowRequest request, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MailMessage>>(Rows);
        public Task<MailMessageBody> LoadBodyAsync(string messageId, bool allowRemoteContent = false, CancellationToken cancellationToken = default) => Task.FromResult(new MailMessageBody(messageId, "Body", null, [new("part", "fixture.pdf", "application/pdf", 123)], new([], ["first@example.test", "second@example.test"], ["cc@example.test"], "thread@example.test")));
        public Task<IReadOnlyList<MailMessage>> SearchAsync(string query, int limit = 100, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MailMessage>>(Rows);
        private static IReadOnlySet<string> ChangeFlags(IReadOnlySet<string> flags, MailAction action)
        {
            var result = flags.ToHashSet();
            if (action == MailAction.Flag) result.Add("Flagged");
            if (action == MailAction.Unflag) result.Remove("Flagged");
            if (action == MailAction.MarkRead) result.Add("Seen");
            if (action == MailAction.MarkUnread) result.Remove("Seen");
            return result;
        }
        public Task ApplyAsync(IReadOnlyList<string> messageIds, MailAction action, string? destinationFolderId = null, CancellationToken token = default)
        {
            if (FailActions) throw new IOException();
            Actions.Add(action);
            Rows = Rows.Select(row => messageIds.Contains(row.Id) ? row with { Flags = ChangeFlags(row.Flags, action) } : row).ToArray();
            return Task.CompletedTask;
        }
    }
}
