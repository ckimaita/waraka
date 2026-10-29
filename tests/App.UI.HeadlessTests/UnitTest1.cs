using App.UI.Commands;
using App.UI.Localization;
using App.Core.Mail;
using App.Core.Providers;
using App.Core.Time;
using App.Mail.Rendering;
using App.UI.Mail;
using App.UI.Shell;
using System.Globalization;

namespace App.UI.HeadlessTests;

public class M0UiFoundationTests
{
    [Fact]
    public void RegistryReportsDuplicateKeyBindings()
    {
        var registry = new CommandRegistry();
        registry.Register(new CommandDefinition("mail.reply", "MailReply", "reader"));
        registry.Register(new CommandDefinition("mail.forward", "MailForward", "reader"));

        var conflicts = registry.FindConflicts([
            new Keymap("reader", [
                new KeyBinding("R", "mail.reply"),
                new KeyBinding("R", "mail.forward")
            ])]);

        var conflict = Assert.Single(conflicts);
        Assert.Equal("reader", conflict.Context);
        Assert.Equal("R", conflict.Key);
    }

    public class ShellNavigationTests
    {
        [Fact]
        public void AllMockDestinationsAreVisibleButDeferredDestinationsAreDisabled()
        {
            var navigation = new ShellNavigationModel();

            Assert.Equal(5, navigation.Destinations.Count);
            Assert.Contains(navigation.Destinations, item => item.Destination == ShellDestination.Mail && item.IsEnabled);
            Assert.Contains(navigation.Destinations, item => item.Destination == ShellDestination.Attachments && item.IsEnabled);
            Assert.Contains(navigation.Destinations, item => item.Destination == ShellDestination.Calendar && !item.IsEnabled);
            Assert.Contains(navigation.Destinations, item => item.Destination == ShellDestination.Contacts && !item.IsEnabled);
        }

        [Fact]
        public void DisabledDestinationDoesNotChangeSelection()
        {
            var navigation = new ShellNavigationModel();

            Assert.False(navigation.TryNavigate(ShellDestination.Calendar));
            Assert.Equal(ShellDestination.Mail, navigation.SelectedDestination);
            Assert.True(navigation.TryNavigate(ShellDestination.Attachments));
            Assert.Equal(ShellDestination.Attachments, navigation.SelectedDestination);
        }

        [Fact]
        public void LayoutSwitchesToCompactForNarrowWidths()
        {
            var navigation = new ShellNavigationModel();

            navigation.SetAvailableWidth(1280);
            Assert.Equal(ShellLayoutMode.Wide, navigation.LayoutMode);
            navigation.SetAvailableWidth(800);
            Assert.Equal(ShellLayoutMode.Compact, navigation.LayoutMode);
        }
    }

    public class ReadMailHeadlessTests
    {
        [Fact]
        public void RendererRemovesScriptsEventsAndRemoteSources()
        {
            var renderer = new SafeMessageRenderer();
            var body = renderer.Render(new MessageContent("1", "plain", "<p onclick='bad()'>Hello</p><script>alert(1)</script><img src='https://example.test/x'>", []));

            Assert.DoesNotContain("<script", body.SanitizedHtml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("onclick", body.SanitizedHtml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("https://", body.SanitizedHtml, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void RendererPreservesRemoteImagesOnlyWhenExplicitlyAllowed()
        {
            var renderer = new SafeMessageRenderer();
            var body = renderer.Render(new MessageContent("1", null, "<img src='https://example.test/x'>", []), allowRemoteContent: true);

            Assert.Contains("https://example.test/x", body.SanitizedHtml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<script", body.SanitizedHtml, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task ViewModelPreservesPartialDataWhenOffline()
        {
            var viewModel = new ReadMailViewModel(new FakeReadMailService(), new FixedClock());
            await viewModel.LoadAsync("inbox");
            await viewModel.LoadAsync("inbox");

            Assert.Equal(ReadMailStatus.Offline, viewModel.State.Status);
            Assert.Single(viewModel.Messages);
            viewModel.MoveSelection(1);
            Assert.Equal("1", viewModel.SelectedMessage?.Id);
        }

        [Fact]
        public async Task ViewModelLoadsFoldersAndSelectsFirst()
        {
            var fakeService = new FakeReadMailService();
            var viewModel = new ReadMailViewModel(fakeService, new FixedClock());
            await viewModel.LoadFoldersAsync();

            Assert.Equal(2, viewModel.Folders.Count);
            Assert.NotNull(viewModel.SelectedFolder);
            Assert.Equal("inbox", viewModel.SelectedFolder.Id);
        }

        [Fact]
        public void RemoteImagesAreBlockedByDefaultAndCanBeUnblocked()
        {
            var viewModel = new ReadMailViewModel(new FakeReadMailService(), new FixedClock());
            Assert.True(viewModel.BlockRemoteImages);
            viewModel.BlockRemoteImages = false;
            Assert.False(viewModel.BlockRemoteImages);
        }

        [Fact]
        public async Task SelectingMessageLoadsBody()
        {
            var fakeService = new FakeReadMailService();
            var viewModel = new ReadMailViewModel(fakeService, new FixedClock());
            await viewModel.LoadAsync("inbox");

            Assert.NotNull(viewModel.SelectedMessage);
            Assert.NotNull(viewModel.SelectedMessageBody);
            Assert.Equal("Message text content", viewModel.SelectedMessageBody.PlainText);
        }

        [Fact]
        public async Task AlwaysLoadRemoteImagesCanBeSetForSelectedSender()
        {
            var viewModel = new ReadMailViewModel(new FakeReadMailService(), new FixedClock());
            await viewModel.LoadAsync("inbox");

            viewModel.AlwaysLoadRemoteImagesForSender = true;

            Assert.True(viewModel.AlwaysLoadRemoteImagesForSender);
            Assert.False(viewModel.BlockRemoteImages);
        }

        private sealed class FakeReadMailService : IReadMailService
        {
            private bool loaded;
            public Task<IReadOnlyList<MailFolder>> LoadFoldersAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<MailFolder>>([
                    new("inbox", "Inbox", "inbox", true),
                new("sent", "Sent", "sent", true)
                ]);

            public Task<IReadOnlyList<MailMessage>> LoadWindowAsync(MailWindowRequest request, CancellationToken cancellationToken = default)
            {
                if (loaded) throw new ProviderException(ProviderErrorKind.Network, "offline");
                loaded = true;
                return Task.FromResult<IReadOnlyList<MailMessage>>([new("1", request.FolderId, null, "Subject", "a@example.com", null, null, new HashSet<string>(), false, "Snippet")]);
            }

            public Task<MailMessageBody> LoadBodyAsync(string messageId, bool allowRemoteContent = false, CancellationToken cancellationToken = default) =>
                Task.FromResult(new MailMessageBody(messageId, "Message text content", "<p>Message html content</p>", []));

            public Task<IReadOnlyList<MailMessage>> SearchAsync(string query, int limit = 100, CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<MailMessage>>([]);
        }

        private sealed class FixedClock : IAppClock
        {
            public NodaTime.Instant GetCurrentInstant() => NodaTime.Instant.FromUnixTimeSeconds(1);
        }
    }

    [Fact]
    public void LocalizationCanSwitchCulture()
    {
        var service = new ResourceLocalizationService();
        var changed = false;
        service.CultureChanged += (_, _) => changed = true;

        service.SetCulture(CultureInfo.GetCultureInfo("fr-FR"));

        Assert.True(changed);
        Assert.Equal("Waraka", service.GetString("AppName"));
    }
}
