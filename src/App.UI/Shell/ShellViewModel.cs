using App.UI.Mail;
using App.UI.Compose;
using App.UI.Localization;
using Avalonia.Controls;
using App.Core.Mail;
using System.ComponentModel;

namespace App.UI.Shell;

public sealed class ShellViewModel : INotifyPropertyChanged, IDisposable
{
    public ShellNavigationModel Navigation { get; }
    public QuickReplyViewModel QuickReply { get; }
    public ReadMailViewModel ReadMail { get; }
    public Control ActiveView { get; private set; }
    public Control MailView => mailView;
    public Task RefreshCalendarRemindersAsync() => calendarView?.IsValueCreated == true && calendarView.Value.DataContext is Calendar.CalendarViewModel calendar ? calendar.RefreshRemindersAsync() : Task.CompletedTask;
    public bool HasActiveCalendarWork => calendarView?.IsValueCreated == true && calendarView.Value.DataContext is Calendar.CalendarViewModel { IsBusy: true };
    public Task WaitForCalendarWorkAsync() => calendarView?.IsValueCreated == true && calendarView.Value.DataContext is Calendar.CalendarViewModel calendar ? calendar.WaitForIdleAsync() : Task.CompletedTask;
    public bool HasUnsavedCalendar => calendarView?.IsValueCreated == true && calendarView.Value.DataContext is Calendar.CalendarViewModel { IsDirty: true };
    public bool HasActiveContactWork => contactsView?.IsValueCreated == true && contactsView.Value.DataContext is Contacts.ContactsViewModel { IsBusy: true };
    public Task WaitForContactWorkAsync() => contactsView?.IsValueCreated == true && contactsView.Value.DataContext is Contacts.ContactsViewModel contacts ? contacts.WaitForIdleAsync() : Task.CompletedTask;
    public bool HasUnsavedContacts => contactsView?.IsValueCreated == true && contactsView.Value.DataContext is Contacts.ContactsViewModel { IsDirty: true };
    public bool IsMailActive => ReferenceEquals(ActiveView, mailView);
    public Control? SecondaryView => IsMailActive ? null : ActiveView;
    private readonly ILocalizationService localization;
    private readonly Accounts.AccountSetupViewModel? setup;
    private string? syncStatus;
    public void UpdateAccountSyncStatus(long accountId, string stage, App.Core.Providers.ProviderErrorKind? error, string jobKey) => setup?.UpdateSyncStatus(accountId, stage, error, jobKey);
    public void UpdateSyncStatus(string stage) { ReadMail.IsSyncing = stage is "queued" or "started" or "folders"; syncStatus = stage == "error" ? "StatusError" : ReadMail.IsSyncing ? "StatusLoading" : null; PropertyChanged?.Invoke(this, new(nameof(StatusText))); }

    public ShellViewModel(ReadMailViewModel readMailViewModel, MailPlaceholderView mailView, Func<AttachmentsPlaceholderView> createAttachments, Func<ComposeView> createCompose, DeferredDestinationView deferredView, ILocalizationService localization, Commands.CommandRegistry commands, Func<Storage.StorageView> createStorage, Accounts.AccountSetupViewModel? setup = null, IComposeService? quickComposer = null, App.Core.Accounts.IActiveAccountScope? activeAccount = null, Func<Contacts.ContactsView>? createContacts = null, Func<Calendar.CalendarView>? createCalendar = null)
    {
        Navigation = new(enableContacts: createContacts is not null, enableCalendar: createCalendar is not null);
        QuickReply = new(quickComposer, activeAccount, () => (readMailViewModel.SelectedMessage, readMailViewModel.HasLoadedBody ? readMailViewModel.SelectedMessageBody : null));
        this.localization = localization;
        this.setup = setup;
        ReadMail = readMailViewModel;
        this.storageView = new(createStorage);
        if (setup is not null) setup.AccountChanged += OnAccountChanged;
        localization.CultureChanged += OnCultureChanged;
        ReadMail.PropertyChanged += OnReadMailPropertyChanged;
        mailView.QuickReply = QuickReply;
        mailView.DataContext = readMailViewModel;
        ActiveView = mailView;
        this.mailView = mailView;
        this.attachmentsView = new(() =>
        {
            var view = createAttachments();
            if (view.DataContext is Attachments.AttachmentsViewModel files)
            {
                files.GoToMessage += async item => { await ReadMail.OpenMessageAsync(item.FolderId, item.MessageId); Navigate(ShellDestination.Mail); };
                files.GoToLibrarySource += async source =>
                {
                    if (activeAccount?.AccountId is { } current && current != source.AccountId) return;
                    await ReadMail.OpenMessageAsync(source.FolderId.ToString(System.Globalization.CultureInfo.InvariantCulture), source.MessageId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    Navigate(ShellDestination.Mail);
                };
            }
            return view;
        });
        calendarView = createCalendar is null ? null : new(createCalendar);
        contactsView = createContacts is null ? null : new(() =>
        {
            var view = createContacts();
            if (view.DataContext is Contacts.ContactsViewModel activityContacts)
            {
                activityContacts.MessageRequested += async item => { await ReadMail.OpenMessageAsync(item.FolderId, item.Id); Navigate(ShellDestination.Mail); };
                activityContacts.FilesRequested += async id => { if (attachmentsView.Value.DataContext is Attachments.AttachmentsViewModel files) await files.ShowContactAsync(id); Navigate(ShellDestination.Attachments); };
            }
            if (view.DataContext is Contacts.ContactsViewModel contacts) contacts.ComposeRequested += address =>
            {
                var composer = createCompose(); if (composer.DataContext is ComposeViewModel model) model.To = address;
                ComposeRequested?.Invoke(composer); return Task.CompletedTask;
            };
            return view;
        });
        this.createCompose = createCompose;
        Commands = commands;
        commands.ExecutionFailed += OnExecutionFailed;
        DeferCommands(this.attachmentsView, "attachments", ShellDestination.Attachments);
        if (calendarView is not null) DeferCommands(calendarView, "calendar", ShellDestination.Calendar);
        if (contactsView is not null) DeferCommands(contactsView, "contacts", ShellDestination.Contacts);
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
        commands.Bind("mail.link.open", () => mailView.OpenPendingLinkAsync());
        commands.Bind("mail.print", mailView.PrintAsync);
        commands.Bind("mail.code.copy", mailView.CopyVerificationCodeAsync);
        commands.Bind("mail.library", async () =>
        {
            if (ReadMail.SelectedMessage?.Id is not { } id || !long.TryParse(id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var localId)) return;
            if (attachmentsView.Value.DataContext is Attachments.AttachmentsViewModel files) await files.ShowLibraryMessageAsync(localId);
            Navigate(ShellDestination.Attachments);
        });
        commands.Bind("mail.sender.copyname", () => mailView.CopySenderAsync(true));
        commands.Bind("mail.sender.copyaddress", () => mailView.CopySenderAsync(false));
        commands.Bind("mail.quickreply", () => { QuickReply.Toggle(ReadMail.SelectedMessage, ReadMail.HasLoadedBody ? ReadMail.SelectedMessageBody : null); if (QuickReply.IsOpen) mailView.FocusQuickReply(); return Task.CompletedTask; });
        commands.Bind("mail.quickreply.send", QuickReply.SendAsync);
        commands.Bind("mail.quickreply.discard", () => { QuickReply.Discard(); return Task.CompletedTask; });
        commands.Bind("mail.quickreply.undo", QuickReply.UndoAsync);
        commands.Bind("mail.attachments", async () =>
        {
            if (ReadMail.SelectedMessage is not { } message) return;
            if (attachmentsView.Value.DataContext is Attachments.AttachmentsViewModel files) await files.ShowMessageAsync(message.Id);
            Navigate(ShellDestination.Attachments);
        });
        commands.Bind("mail.flag.toggle", ReadMail.ToggleFlagAsync);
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
        if (args.PropertyName is nameof(ReadMailViewModel.SelectedMessage) or nameof(ReadMailViewModel.SelectedMessageBody) or nameof(ReadMailViewModel.HasLoadedBody))
            QuickReply.UpdateSelection(ReadMail.SelectedMessage, ReadMail.HasLoadedBody ? ReadMail.SelectedMessageBody : null);
        if (args.PropertyName is nameof(ReadMailViewModel.State) or nameof(ReadMailViewModel.LastUpdated))
        {
            PropertyChanged?.Invoke(this, new(nameof(StatusText)));
        }
    }

    private readonly Lazy<Calendar.CalendarView>? calendarView;
    private readonly Lazy<Contacts.ContactsView>? contactsView;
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
        var wasMailActive = IsMailActive;
        ActiveView = destination switch
        {
            ShellDestination.Mail => mailView,
            ShellDestination.Attachments => attachmentsView.Value,
            ShellDestination.Settings => storageView.Value,
            ShellDestination.Contacts => contactsView?.Value ?? (Control)deferredView,
            ShellDestination.Calendar => calendarView?.Value ?? (Control)deferredView,

            _ => deferredView,
        };
        ReadMail.IsReaderVisible = IsMailActive;
        if (IsMailActive && !wasMailActive) _ = ReadMail.LoadBodyAsync(ReadMail.SelectedMessage?.Id, markRead: true);
        PropertyChanged?.Invoke(this, new(nameof(ActiveView)));
        PropertyChanged?.Invoke(this, new(nameof(IsMailActive)));
        PropertyChanged?.Invoke(this, new(nameof(SecondaryView)));
    }
    public Task RefreshActiveContactsAsync() => contactsView?.IsValueCreated == true && ReferenceEquals(ActiveView, contactsView.Value) && contactsView.Value.DataContext is Contacts.ContactsViewModel { CanBrowse: true } contacts ? contacts.RefreshAsync() : Task.CompletedTask;
    public Task RefreshActiveAttachmentsAsync() => attachmentsView.IsValueCreated && ReferenceEquals(ActiveView, attachmentsView.Value)
        && attachmentsView.Value.DataContext is Attachments.AttachmentsViewModel { IsBusy: false, HasExplicitMessageFilter: false } files ? files.LoadAsync() : Task.CompletedTask;
    private async Task OnAccountChanged() { if (attachmentsView.IsValueCreated && attachmentsView.Value.DataContext is Attachments.AttachmentsViewModel files) files.InvalidateLibraryAccount(); if (contactsView?.IsValueCreated == true && contactsView.Value.DataContext is Contacts.ContactsViewModel contacts) { contacts.InvalidateActivity(); await contacts.RefreshActivityAsync(); } await ReadMail.ReloadAccountAsync(); }
    private void OnExecutionFailed(string command) => UpdateSyncStatus("error");
    private void OnCultureChanged(object? sender, EventArgs e)
    {
        PropertyChanged?.Invoke(this, new(nameof(StatusText))); PropertyChanged?.Invoke(this, new(nameof(FlowDirection)));
        foreach (var item in Navigation.Destinations) item.RefreshLabel(); ReadMail.RefreshCulture(); QuickReply.RefreshCulture();
        if (contactsView?.IsValueCreated == true && contactsView.Value.DataContext is Contacts.ContactsViewModel contacts) contacts.RefreshCulture();
        if (calendarView?.IsValueCreated == true && calendarView.Value.DataContext is Calendar.CalendarViewModel calendar) calendar.RefreshCulture();
    }
    public void Dispose()
    {
        localization.CultureChanged -= OnCultureChanged;
        ReadMail.PropertyChanged -= OnReadMailPropertyChanged;
        Commands.ExecutionFailed -= OnExecutionFailed;
        if (setup is not null) setup.AccountChanged -= OnAccountChanged;
    }
}
