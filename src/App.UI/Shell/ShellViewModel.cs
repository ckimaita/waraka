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

    public ShellViewModel(ReadMailViewModel readMailViewModel, MailPlaceholderView mailView, AttachmentsPlaceholderView attachmentsView, Func<ComposeView> createCompose, DeferredDestinationView deferredView, ILocalizationService localization, Commands.CommandRegistry commands, Storage.StorageView storageView)
    {
        this.localization = localization;
        this.storageView = storageView;
        localization.CultureChanged += (_, _) => { PropertyChanged?.Invoke(this, new(nameof(StatusText))); PropertyChanged?.Invoke(this, new(nameof(FlowDirection))); foreach (var item in Navigation.Destinations) item.RefreshLabel(); };
        ReadMail = readMailViewModel;
        ReadMail.PropertyChanged += OnReadMailPropertyChanged;
        mailView.DataContext = readMailViewModel;
        ActiveView = mailView;
        this.mailView = mailView;
        this.attachmentsView = attachmentsView;
        this.createCompose = createCompose;
        Commands = commands;
        commands.ExecutionFailed += _ => UpdateSyncStatus("error");
        foreach (var item in Navigation.Destinations.Where(i => i.IsEnabled))
        {
            var destination = item.Destination;
            commands.Bind(item.CommandId, () => { Navigate(destination); return Task.CompletedTask; });
        }
        commands.Bind("compose.open", () => { Navigate(ShellDestination.Compose); return Task.CompletedTask; });
        commands.Bind("mail.next", () => { ReadMail.MoveSelection(1); return Task.CompletedTask; });
        commands.Bind("mail.previous", () => { ReadMail.MoveSelection(-1); return Task.CompletedTask; });
        commands.Bind("mail.back", () => { ReadMail.SelectedMessage = null; return Task.CompletedTask; });
        commands.Bind("mail.refresh", () => ReadMail.LoadFoldersAsync());
        commands.Bind("mail.more", () => ReadMail.LoadMoreAsync());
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

    private readonly Storage.StorageView storageView;
    private readonly MailPlaceholderView mailView;
    private readonly AttachmentsPlaceholderView attachmentsView;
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

    public void Navigate(ShellDestination destination)
    {
        if (destination == ShellDestination.Compose) { ComposeRequested?.Invoke(createCompose()); return; }
        if (!Navigation.TryNavigate(destination)) return;
        ActiveView = destination switch
        {
            ShellDestination.Mail => mailView,
            ShellDestination.Attachments => attachmentsView,
            ShellDestination.Settings => storageView,

            _ => deferredView,
        };
        PropertyChanged?.Invoke(this, new(nameof(ActiveView)));
    }
}
