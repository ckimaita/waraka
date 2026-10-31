using Microsoft.Extensions.DependencyInjection;
using Avalonia.Controls;
using Avalonia;
using App.Core.Accounts;
using App.Core.Mail;
using App.UI.Mail;

namespace App.UI.HeadlessTests;

public sealed class QuickReplyTests
{
    [Fact]
    public async Task ShellSelectionChangesRetargetAnAlreadyOpenEditor()
    {
        var directory = Path.Combine(Path.GetTempPath(), "waraka-quick-target-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = Avalonia.Headless.HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
            await session.Dispatch(async () =>
            {
                using var host = global::App.Desktop.Program.CreateHost(new global::App.Platform.Paths.AppPaths(directory));
                var services = host.Services;
                await services.GetRequiredService<global::App.Data.Sqlite.SqliteDatabase>().InitializeAsync();
                var account = await services.GetRequiredService<global::App.Data.Repositories.AccountRepository>().AddAsync("Fixture", "imap", "me@example.test", "{}", "fixture-reference", "{}");
                services.GetRequiredService<IActiveAccountScope>().Select(account);
                var folder = await services.GetRequiredService<global::App.Data.Repositories.MailFolderRepository>().UpsertAsync(account, "INBOX", "inbox", null, null, null, null);
                var repository = services.GetRequiredService<global::App.Data.Repositories.MailReadRepository>();
                var first = await repository.UpsertMessageAsync(folder, "first", "First subject", "first@example.test", null, null, null, 1, false, "cached", null);
                var second = await repository.UpsertMessageAsync(folder, "second", "Second subject", "second@example.test", null, null, null, 1, false, "cached", null);
                await repository.SaveBodyAsync(first, "First original", null, null, null);
                await repository.SaveBodyAsync(second, "Second original", null, null, null);
                var shell = services.GetRequiredService<global::App.UI.Shell.ShellViewModel>();
                var window = new Window { Content = new global::App.UI.Shell.ShellView { DataContext = shell }, Width = 1024, Height = 768 };
                try
                {
                    window.Show();
                    await shell.ReadMail.OpenMessageAsync(folder.ToString(), first.ToString());
                    await shell.Commands.ExecuteAsync("mail.quickreply"); await shell.QuickReply.WaitForPreparationAsync();
                    shell.QuickReply.Body = "Keep first reply";
                    var toggle = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(b => Equals(b.Tag, "mail.quickreply"));
                    Assert.True(toggle.IsChecked);
                    await shell.Commands.ExecuteAsync("mail.quickreply");
                    Assert.False(shell.QuickReply.IsOpen); Assert.False(toggle.IsChecked); Assert.False(shell.QuickReply.CanSend);
                    await shell.Commands.ExecuteAsync("mail.quickreply.send");
                    Assert.Equal("Keep first reply", shell.QuickReply.Body);
                    await shell.Commands.ExecuteAsync("mail.quickreply"); await shell.QuickReply.WaitForPreparationAsync();
                    Assert.True(toggle.IsChecked); Assert.Equal("Keep first reply", shell.QuickReply.Body);
                    await shell.ReadMail.OpenMessageAsync(folder.ToString(), second.ToString());
                    await shell.QuickReply.WaitForPreparationAsync();
                    Assert.True(shell.QuickReply.IsOpen); Assert.Equal("second@example.test", shell.QuickReply.Recipient);
                    Assert.Equal("Re: Second subject", shell.QuickReply.Subject); Assert.Contains("> Second original", shell.QuickReply.Quote);
                    Assert.Empty(shell.QuickReply.Body);
                    await shell.ReadMail.OpenMessageAsync(folder.ToString(), first.ToString()); await shell.QuickReply.WaitForPreparationAsync();
                    Assert.Equal("first@example.test", shell.QuickReply.Recipient); Assert.Equal("Keep first reply", shell.QuickReply.Body);
                }
                finally { window.Close(); }
                return true;
            }, CancellationToken.None);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task InlineEditorAndSendActionsFitInTheMinimumWindow()
    {
        using var session = Avalonia.Headless.HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(() =>
        {
            var active = new ActiveAccountScope(); active.Select(17);
            var quick = new QuickReplyViewModel(new Composer(), active);
            var message = new MailMessage("one", "inbox", null, "Subject", "from@example.test", null, null, new HashSet<string>(), false, null);
            var model = new ReadMailViewModel(new EmptyMail(), new App.Core.Time.SystemAppClock());
            var view = new App.UI.Shell.MailPlaceholderView { DataContext = model, QuickReply = quick };
            var window = new Avalonia.Controls.Window { Content = view, Width = 1024, Height = 768 };
            try
            {
                window.Show(); model.SelectedMessage = message; quick.Begin(message, null); view.FocusQuickReply();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var editor = view.FindControl<Avalonia.Controls.TextBox>("QuickReplyEditor")!;
                Assert.True(editor.IsEffectivelyVisible); Assert.True(editor.Bounds.Height > 20);
                var send = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.Button>().Single(b => Equals(b.Tag, "mail.quickreply.send"));
                var point = send.TranslatePoint(default, window); Assert.NotNull(point);
                Assert.True(point.Value.Y >= 0 && point.Value.Y + send.Bounds.Height <= window.Bounds.Height);
            }
            finally { window.Close(); }
            return Task.FromResult(true);
        }, CancellationToken.None);
    }
    private sealed class EmptyMail : IReadMailService
    {
        public Task<IReadOnlyList<MailFolder>> LoadFoldersAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MailFolder>>([]);
        public Task<IReadOnlyList<MailMessage>> LoadWindowAsync(MailWindowRequest request, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MailMessage>>([]);
        public Task<MailMessageBody> LoadBodyAsync(string messageId, bool allowRemoteContent = false, CancellationToken cancellationToken = default) => Task.FromResult(new MailMessageBody(messageId, "Body", null, []));
        public Task<IReadOnlyList<MailMessage>> SearchAsync(string query, int limit = 100, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MailMessage>>([]);
    }

    [Fact]
    public async Task PlainQuickReplyQuotesTheOriginalSubjectAndBodyAndUsesTheOriginalThread()
    {
        var active = new ActiveAccountScope(); active.Select(17);
        var composer = new Composer(); var model = new QuickReplyViewModel(composer, active);
        var message = new MailMessage("one", "inbox", null, "Subject", "from@example.test", null, null, new HashSet<string>(), false, null);
        var content = new MailMessageBody("one", "Private original body", null, [], new(["reply@example.test"], ["me@example.test"], [], "original@example.test", ["parent@example.test"], false));
        model.Begin(message, content); await model.WaitForPreparationAsync(); Assert.False(model.CanSend);
        model.Body = "Authored reply only";
        active.Select(18); await model.SendAsync(); Assert.Empty(composer.Sent); Assert.Equal("Authored reply only", model.Body);
        active.Select(17); await model.SendAsync();
        var draft = Assert.Single(composer.Sent);
        Assert.Equal(17, draft.AccountId); Assert.Equal("reply@example.test", draft.To);
        Assert.Equal("original@example.test", draft.InReplyTo); Assert.Contains("original@example.test", draft.References!);
        Assert.StartsWith("Authored reply only\n\n", draft.Body); Assert.Contains("> Subject: Subject", draft.Body); Assert.Contains("> Private original body", draft.Body); Assert.Null(draft.Smime); Assert.Null(draft.Attachments);
        Assert.True(model.CanUndo); Assert.False(model.CanSend);
        model.Body = "New text"; Assert.False(model.CanUndo);
        model.Body = ""; await model.UndoAsync(); Assert.Equal("Authored reply only", model.Body);
        Assert.False(model.CanUndo); Assert.True(model.CanSend);
        model.Discard(); Assert.False(model.IsOpen); Assert.Empty(model.Body);
    }

    [Fact]
    public async Task FailureRetainsTextAndAnotherMessageCannotOverwriteAnUnsentReply()
    {
        var active = new ActiveAccountScope(); active.Select(17); var composer = new Composer { Fail = true };
        var model = new QuickReplyViewModel(composer, active);
        var message = new MailMessage("one", "inbox", null, "One", "first@example.test", null, null, new HashSet<string>(), false, null);
        model.Begin(message, new("one", "First original", null, [])); await model.WaitForPreparationAsync(); model.Body = "Keep this";
        model.Begin(message with { Id = "two", From = "second@example.test" }, new("two", "Second original", null, []));
        await model.WaitForPreparationAsync(); Assert.Equal("second@example.test", model.Recipient); Assert.Empty(model.Body);
        model.UpdateSelection(message, new("one", "First original", null, [])); await model.WaitForPreparationAsync();
        Assert.Equal("first@example.test", model.Recipient); Assert.Equal("Keep this", model.Body);
        await model.SendAsync(); Assert.Equal("Keep this", model.Body); Assert.False(model.IsBusy); Assert.True(model.CanSend);
        composer.Fail = false; await model.SendAsync(); Assert.Equal("first@example.test", Assert.Single(composer.Sent).To);
    }

    [Fact]
    public async Task AnOpenReplyTracksSelectionAndDoesNotReuseThePreviousRecipientOrQuote()
    {
        var active = new ActiveAccountScope(); active.Select(17); var composer = new Composer();
        var first = new MailMessage("one", "inbox", null, "First subject", "first@example.test", null, null, new HashSet<string>(), false, null);
        var second = first with { Id = "two", Subject = "Re: Second subject", From = "second@example.test" };
        var firstBody = new MailMessageBody("one", "First original", null, [], new([], [], [], "first-thread@example.test"));
        var secondBody = new MailMessageBody("two", "Second original\r\nSecond line", null, [], new(["reply-second@example.test"], [], [], "second-thread@example.test"));
        MailMessage? selected = first; MailMessageBody? content = firstBody;
        var model = new QuickReplyViewModel(composer, active, () => (selected, content));
        model.Begin(first, firstBody); await model.WaitForPreparationAsync(); model.Body = "First reply"; await model.SendAsync();
        selected = second; content = firstBody;
        model.UpdateSelection(selected, content); Assert.False(model.CanSend); Assert.False(model.CanUndo); Assert.Empty(model.Quote);
        content = secondBody; model.UpdateSelection(selected, content); await model.WaitForPreparationAsync();
        Assert.True(model.IsOpen); Assert.Equal("reply-second@example.test", model.Recipient); Assert.Equal("Re: Second subject", model.Subject);
        model.Body = "Second reply"; await model.SendAsync();
        var outgoing = composer.Sent[1]; Assert.Equal("reply-second@example.test", outgoing.To);
        Assert.Equal("second-thread@example.test", outgoing.InReplyTo); Assert.Contains("> Subject: Re: Second subject", outgoing.Body);
        Assert.Contains("> Second original\n> Second line", outgoing.Body); Assert.DoesNotContain("First original", outgoing.Body);
        Assert.DoesNotContain("First reply", outgoing.Body);
    }

    [Fact]
    public async Task NavigationDuringAnInFlightSendCannotClearOrRetargetTheNextReply()
    {
        var active = new ActiveAccountScope(); active.Select(17);
        var completion = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        var composer = new Composer { Pending = completion }; var model = new QuickReplyViewModel(composer, active);
        var message = new MailMessage("one", "inbox", null, "One", "first@example.test", null, null, new HashSet<string>(), false, null);
        model.Begin(message, new("one", "First original", null, [])); await model.WaitForPreparationAsync(); model.Body = "First reply";
        var sending = model.SendAsync(); Assert.True(model.IsBusy);
        model.UpdateSelection(message with { Id = "two", From = "second@example.test" }, new("two", "Second original", null, []));
        await model.WaitForPreparationAsync(); model.Body = "Keep second reply";
        completion.SetResult(12L); await sending;
        Assert.Equal("second@example.test", model.Recipient); Assert.Equal("Keep second reply", model.Body); Assert.False(model.CanUndo);
        Assert.Equal("first@example.test", Assert.Single(composer.Sent).To);
    }

    [Fact]
    public async Task SendRechecksSelectionAndProtectedOriginalsCannotBeQuotedAsPlainText()
    {
        var active = new ActiveAccountScope(); active.Select(17); var composer = new Composer();
        var first = new MailMessage("one", "inbox", null, "First", "first@example.test", null, null, new HashSet<string>(), false, null);
        MailMessage? selected = first; MailMessageBody? content = new("one", "First original", null, []);
        var model = new QuickReplyViewModel(composer, active, () => (selected, content));
        model.Begin(first, content); await model.WaitForPreparationAsync(); model.Body = "Keep first";
        selected = first with { Id = "two", From = "second@example.test" }; content = null;
        await model.SendAsync(); Assert.Empty(composer.Sent); Assert.Empty(model.Body); Assert.False(model.CanSend);
        content = new("two", "Decrypted secret", null, [], new([], [], [], null, WasEncrypted: true));
        model.UpdateSelection(selected, content); await model.WaitForPreparationAsync(); model.Body = "Second reply";
        await model.SendAsync(); Assert.Empty(composer.Sent); Assert.Empty(model.Quote);
        selected = first; content = new("one", "First original", null, []);
        model.UpdateSelection(selected, content); await model.WaitForPreparationAsync(); Assert.Equal("Keep first", model.Body);
    }

    private sealed class Composer : IComposeService
    {
        public bool Fail;
        public TaskCompletionSource<long>? Pending;
        public List<ComposeDraft> Sent { get; } = [];
        public Task<long> SaveToOutboxAsync(ComposeDraft draft, CancellationToken cancellationToken = default)
        { if (Fail) throw new IOException(); Sent.Add(draft); return Pending?.Task ?? Task.FromResult(12L); }
        public Task<bool> UndoAsync(long id, CancellationToken token = default) => Task.FromResult(true);
        public Task<string> SaveDraftAsync(string? id, ComposeDraft draft, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Quick reply must never autosave.");
        public Task DiscardDraftAsync(string id, CancellationToken cancellationToken = default) => throw new InvalidOperationException("No persisted quick-reply draft exists.");
        public Task<IReadOnlyList<LocalComposeDraft>> ListDraftsAsync(long accountId, CancellationToken cancellationToken = default) => throw new InvalidOperationException("No draft handling in quick reply.");
    }
}
