using App.Core.Accounts;
using App.Core.Mail;
using App.UI.Attachments;
using App.UI.Localization;
using App.UI.Shell;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NodaTime;

namespace App.UI.HeadlessTests;

public sealed class AttachmentHandoffTests
{
    private static AttachmentOccurrence Item(long id) => new(id, "message", "folder", "sample.txt", "text/plain", "other", 7, "received", null, null, Instant.FromUnixTimeSeconds(0), true);

    [Fact]
    public async Task SelectionChangesDoNotRetargetTheCapturedDownloadAndAccountChangesCancelHandoff()
    {
        var files = new Files(); var accounts = new ActiveAccountScope(); accounts.Select(1);
        var model = new AttachmentsViewModel(files, accounts) { Selected = Item(1) };
        var handoff = new Handoff();
        var running = model.HandoffAsync(model.Selected!, handoff, null, _ => Task.FromResult(true), _ => Task.FromResult(true));
        await handoff.Started.Task; Assert.True(model.IsBusy);
        model.Selected = Item(2); accounts.Select(2);
        handoff.Proceed.SetResult(); await running;
        Assert.Equal(1, files.CopiedId); Assert.False(handoff.Current); Assert.False(model.IsBusy);
        Assert.Equal(ResourceLocalizationService.Shared.GetString("StatusReady"), model.Status);
    }

    [Fact]
    public async Task OpenDialogShowsScannerStateAndRequiresExplicitAction()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(async () =>
        {
            var owner = new Window(); owner.Show();
            var result = AttachmentsPlaceholderView.ConfirmAsync(owner, Item(1), new(true, false, false), CancellationToken.None);
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(owner.OwnedWindows);
            var labels = dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains(ResourceLocalizationService.Shared.GetString("AttachmentScannerUnavailable"), labels);
            Assert.False(result.IsCompleted);
            var cancel = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.IsCancel);
            Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(cancel)));
            cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(await result); owner.Close(); return true;
        }, CancellationToken.None);
    }

    private sealed class Files : IAttachmentService
    {
        public long CopiedId;
        public Task<AttachmentPage> QueryAsync(AttachmentQuery query, CancellationToken token = default) => Task.FromResult(new AttachmentPage([], 0));
        public Task CopyToAsync(long id, Stream destination, CancellationToken token = default) { CopiedId = id; return Task.CompletedTask; }
    }

    private sealed class Handoff : IAttachmentHandoff
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Proceed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Current;
        public async Task<AttachmentHandoffResult> ExecuteAsync(AttachmentOccurrence item, string? savePath, Func<Stream, CancellationToken, Task> download,
            Func<AttachmentHandoffPrompt, Task<bool>> confirm, Func<string, Task<bool>> launch, Func<bool> stillCurrent, CancellationToken cancellationToken = default)
        {
            Started.SetResult(); await Proceed.Task;
            using var stream = new MemoryStream(); await download(stream, cancellationToken);
            Current = stillCurrent(); return Current ? AttachmentHandoffResult.Opened : AttachmentHandoffResult.Cancelled;
        }
    }
}
