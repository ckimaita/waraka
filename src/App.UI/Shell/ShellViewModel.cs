using App.UI.Mail;
using App.UI.Compose;
using App.UI.Localization;
using Avalonia.Controls;
using App.Core.Mail;
using System.ComponentModel;

namespace App.UI.Shell;

public sealed class ShellViewModel : INotifyPropertyChanged
{
    public ShellNavigationModel Navigation { get; } = new();
    public ReadMailViewModel ReadMail { get; }
    public Control ActiveView { get; private set; }
    private readonly ILocalizationService localization;
    private string? syncStatus;
    public void UpdateSyncStatus(string stage) { syncStatus = stage == "error" ? "StatusError" : stage == "started" ? "StatusLoading" : null; PropertyChanged?.Invoke(this, new(nameof(StatusText))); }

    public ShellViewModel(ReadMailViewModel readMailViewModel, MailPlaceholderView mailView, Func<AttachmentsPlaceholderView> createAttachments, Func<ComposeView> createCompose, DeferredDestinationView deferredView, ILocalizationService localization, Commands.CommandRegistry commands, Func<Storage.StorageView> createStorage, Accounts.AccountSetupViewModel? setup = null)
    {
        this.localization = localization;
        ReadMail = readMailViewModel;
        this.storageView = new(createStorage);
        if (setup is not null) setup.AccountChanged += () => readMailViewModel.ReloadAccountAsync();
        localization.CultureChanged += (_, _) => { PropertyChanged?.Invoke(this, new(nameof(StatusText))); PropertyChanged?.Invoke(this, new(nameof(FlowDirection))); foreach (var item in Navigation.Destinations) item.RefreshLabel(); ReadMail.RefreshCulture(); };
        ReadMail.PropertyChanged += OnReadMailPropertyChanged;
        mailView.DataContext = readMailViewModel;
        ActiveView = mailView;
        this.mailView = mailView;
        this.attachmentsView = new(() =>
        {
            var view = createAttachments();
            if (view.DataContext is Attachments.AttachmentsViewModel files) files.GoToMessage += async item =>
            {
                Navigate(ShellDestination.Mail);
                await ReadMail.OpenMessageAsync(item.FolderId, item.MessageId);
            };
            return view;
        });
        this.createCompose = createCompose;
        Commands = commands;
        commands.ExecutionFailed += _ => UpdateSyncStatus("error");
        DeferCommands(this.attachmentsView, "attachments", ShellDestination.Attachments);
        DeferCommands(this.storageView, "settings", ShellDestination.Settings);
        DeferCommands(this.storageView, "account", ShellDestination.Settings);
        void DeferCommands<T>(Lazy<T> page, string context, ShellDestination destination) where T : Control
        {
            foreach (var definition in commands.Commands.Where(c => c.Context == context))
            {
                var id = definition.Id;
                commands.Bind(id, async () =>
                {
                    if (page.IsValueCreated) throw new InvalidOperationException("Page did not bind its command.");
                    Navigate(destination);
                    await commands.ExecuteAsync(id);
                });
            }
        }
        foreach (var item in Navigation.Destinations.Where(i => i.IsEnabled))
        {
            var destination = item.Destination;
            commands.Bind(item.CommandId, () => { Navigate(destination); return Task.CompletedTask; });
        }
        commands.Bind("compose.open", () => { Navigate(ShellDestination.Compose); return Task.CompletedTask; });
        commands.Bind("mail.next", () => { ReadMail.MoveSelection(1); return Task.CompletedTask; });
        commands.Bind("mail.previous", () => { ReadMail.MoveSelection(-1); return Task.CompletedTask; });
        commands.Bind("mail.back", () => { ReadMail.SelectedMessage = null; return Task.CompletedTask; });
        commands.Bind("mail.layout.mailboxes", () => { Navigate(ShellDestination.Mail); mailView.FocusMailboxDivider(); return Task.CompletedTask; });
        commands.Bind("mail.layout.headers", () => { Navigate(ShellDestination.Mail); mailView.FocusHeaderDivider(); return Task.CompletedTask; });
        commands.Bind("mail.layout.reset", () => { mailView.ResetPaneWidths(); return Task.CompletedTask; });
        commands.Bind("mail.filters.apply", () => ReadMail.ApplyFiltersAsync());
        commands.Bind("mail.refresh", () => ReadMail.LoadFoldersAsync());
        commands.Bind("mail.more", () => ReadMail.LoadMoreAsync());
        commands.Bind("mail.view.text", () => { ReadMail.ShowPlainText = !ReadMail.ShowPlainText; return Task.CompletedTask; });
        foreach (var action in Enum.GetValues<MailAction>()) commands.Bind("mail.action." + action.ToString().ToLowerInvariant(), () => ReadMail.ApplyActionAsync(action));
        foreach (var action in new[] { "reply", "replyall", "forward" }) commands.Bind("mail." + action, async () =>
        {
            if (setup is not null) await setup.LoadAsync();
            if (ReadMail.SelectedMessage is not null) await ReadMail.LoadBodyAsync(ReadMail.SelectedMessage.Id);
            OpenResponse(action, setup?.SelectedAccount?.Email);
        });
        commands.Bind("mail.images.once", async () => { ReadMail.BlockRemoteImages = false; await ReadMail.LoadBodyAsync(ReadMail.SelectedMessage?.Id); });
        commands.Bind("mail.images.sender", () => ReadMail.AllowSenderAsync());
        this.deferredView = deferredView;
    }

    public Avalonia.Media.FlowDirection FlowDirection => localization.CurrentCulture.TextInfo.IsRightToLeft ? Avalonia.Media.FlowDirection.RightToLeft : Avalonia.Media.FlowDirection.LeftToRight;

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    public string StatusText => syncStatus is not null ? localization.GetString(syncStatus) : ReadMail.State.Status switch
    {
        ReadMailStatus.Loading => localization.GetString("StatusLoading"),
        ReadMailStatus.Offline => localization.GetString("StatusOffline"),
        ReadMailStatus.Error => localization.GetString("StatusError"),
        ReadMailStatus.Partial => localization.GetString("StatusPartial"),
        _ => localization.GetString("StatusReady"),
    };

    private void OnReadMailPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(ReadMailViewModel.State) or nameof(ReadMailViewModel.LastUpdated))
        {
            PropertyChanged?.Invoke(this, new(nameof(StatusText)));
        }
    }

    private readonly Lazy<Storage.StorageView> storageView;
    private readonly MailPlaceholderView mailView;
    private readonly Lazy<AttachmentsPlaceholderView> attachmentsView;
    private readonly Func<ComposeView> createCompose;
    public Commands.CommandRegistry Commands { get; }
    public event Action<ComposeView>? ComposeRequested;
    private readonly DeferredDestinationView deferredView;

    public void OpenDraft(LocalComposeDraft draft)
    {
        var view = createCompose();
        if (view.DataContext is ComposeViewModel vm) vm.Restore(draft);
        ComposeRequested?.Invoke(view);
    }

    private void OpenResponse(string action, string? ownAddress)
    {
        if (ReadMail.SelectedMessage is not { } message) return;
        var view = createCompose();
        if (view.DataContext is ComposeViewModel vm)
        {
            var context = ReadMail.SelectedMessageBody?.ReplyContext;
            vm.SetReplyContext(context, action != "forward");
            var recipients = context?.ReplyTo is { Count: > 0 } replyTo ? replyTo : new[] { message.From ?? "" };
            vm.To = action == "forward" ? "" : string.Join(", ", recipients.Where(a => !string.IsNullOrWhiteSpace(a)));
            if (action == "replyall" && context is not null) vm.Cc = string.Join(", ", context.To.Concat(context.Cc).Where(a => !string.Equals(a, ownAddress, StringComparison.OrdinalIgnoreCase) && !recipients.Contains(a, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase));
            vm.Subject = localization.GetString(action == "forward" ? "MailForwardPrefix" : "MailReplyPrefix") + (message.Subject ?? "");
            vm.Body = "\n\n" + localization.GetString("MailQuotedMessage") + "\n" + (ReadMail.SelectedMessageBody?.PlainText ?? "");
            if (action == "replyall" && context is null) vm.WarnMissingReplyMetadata();
        }
        ComposeRequested?.Invoke(view);
    }

    public void Navigate(ShellDestination destination)
    {
        if (destination == ShellDestination.Compose) { ComposeRequested?.Invoke(createCompose()); return; }
        if (!Navigation.TryNavigate(destination)) return;
        ActiveView = destination switch
        {
            ShellDestination.Mail => mailView,
            ShellDestination.Attachments => attachmentsView.Value,
            ShellDestination.Settings => storageView.Value,

            _ => deferredView,
        };
        PropertyChanged?.Invoke(this, new(nameof(ActiveView)));
    }
}
