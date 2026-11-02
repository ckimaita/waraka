using App.Core.Mail;
using App.Core.Providers;
using App.Mail.Rendering;
using App.UI.Localization;
using App.UI.Mail;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NodaTime;

namespace App.UI.HeadlessTests;

public sealed class MessagePrintTests
{
    private static MailMessage Message => new("1", "folder", null, "<script>subject</script>", "sender@example.test", null, 7, new HashSet<string>(), false, null, "Sender", Instant.FromUtc(2026, 10, 31, 12, 0));

    [Fact]
    public void SnapshotPrintsHeadersAndSanitizedBodyWithoutRemoteResources()
    {
        var renderer = new SafeMessageRenderer();
        var body = new MailMessageBody("1", "Unicode: العربية 日本語 Français", "<p>Visible text</p><script>alert(1)</script><img src='https://example.test/tracker'><iframe src='https://example.test/frame'></iframe>", [], new MailReplyContext([], ["first@example.test", "second@example.test"], ["cc@example.test"], null, []));
        var doc = MessagePrintDocument.Create(Message, body, renderer, ResourceLocalizationService.Shared);
        Assert.Contains("&lt;script&gt;subject&lt;/script&gt;", doc.Html);
        Assert.Contains("first@example.test, second@example.test", doc.Html); Assert.Contains("cc@example.test", doc.Html);
        Assert.Contains("Visible text", doc.Html); Assert.DoesNotContain("<script>", doc.Html); Assert.DoesNotContain("https://example.test/", doc.Html);
        Assert.Contains("script-src 'none'", doc.Html); Assert.Contains("connect-src 'none'", doc.Html); Assert.Contains("background:white", doc.Html);
        Assert.Contains("日本語", doc.PlainText);
    }

    [Fact]
    public void RejectsMismatchedBodyAndOversizedPrintContent()
    {
        var renderer = new SafeMessageRenderer(); var strings = ResourceLocalizationService.Shared;
        Assert.Throws<ArgumentException>(() => MessagePrintDocument.Create(Message, new("other", "body", null, []), renderer, strings));
        Assert.Throws<ArgumentException>(() => MessagePrintDocument.Create(Message, new("1", new string('x', 2_097_153), null, []), renderer, strings));
    }

    [Fact]
    public async Task MissingNativeHostLeavesReadablePreviewAndDisabledPrintWithAccessibleCancel()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(() =>
        {
            var doc = MessagePrintDocument.Create(Message, new("1", "print fixture", null, []), new SafeMessageRenderer(), ResourceLocalizationService.Shared);
            var window = new MessagePrintWindow(doc, () => null); window.Show(); Dispatcher.UIThread.RunJobs();
            var controls = window.GetVisualDescendants().ToArray();
            var print = controls.OfType<Button>().Single(b => AutomationProperties.GetName(b) == ResourceLocalizationService.Shared.GetString("PrintEmail"));
            Assert.False(print.IsEnabled);
            Assert.Contains(controls.OfType<SelectableTextBlock>(), b => b.Text!.Contains("print fixture", StringComparison.Ordinal));
            var close = controls.OfType<Button>().Single(b => b.IsCancel); Assert.True(close.IsDefault);
            close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); return Task.FromResult(true);
        }, CancellationToken.None);
    }
}
