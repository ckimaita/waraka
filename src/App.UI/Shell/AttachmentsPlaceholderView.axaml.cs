using App.Core.Mail;
using App.UI.Attachments;
using App.UI.Commands;
using App.UI.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace App.UI.Shell;

public partial class AttachmentsPlaceholderView : UserControl
{
    private readonly CommandRegistry? commands;
    private readonly IAttachmentHandoff? handoff;
    private CancellationTokenSource? operation;
    private bool choosing;
    private AttachmentsViewModel Model => (AttachmentsViewModel)DataContext!;
    public AttachmentsPlaceholderView() => InitializeComponent();
    public AttachmentsPlaceholderView(AttachmentsViewModel model, CommandRegistry commands, IAttachmentHandoff? handoff = null) : this()
    {
        this.commands = commands; this.handoff = handoff; DataContext = model;
        DetachedFromVisualTree += (_, _) => operation?.Cancel();
        commands.Bind("att.refresh", () => model.LoadAsync()); commands.Bind("att.next", model.NextAsync); commands.Bind("att.previous", model.PreviousAsync);
        commands.Bind("att.view.list", () => model.ChangeViewAsync("list")); commands.Bind("att.view.grid", () => model.ChangeViewAsync("grid")); commands.Bind("att.view.sender", () => model.ChangeViewAsync("sender"));
        commands.Bind("att.email", model.OpenMessageAsync); commands.Bind("att.save", SaveAsync); commands.Bind("att.open", OpenAsync);
        commands.Bind("att.message.clear", model.ClearMessageFilterAsync);
        commands.Bind("att.preview", model.PreviewAsync);
        commands.Bind("att.layout.filters", () => { FilterSplitter.Focus(); return Task.CompletedTask; });
        commands.Bind("library.tab.files", () => model.ChangeLibraryTabAsync(App.Core.Library.LibraryTab.Files));
        commands.Bind("library.tab.links", () => model.ChangeLibraryTabAsync(App.Core.Library.LibraryTab.Links));
        commands.Bind("library.tab.codes", () => model.ChangeLibraryTabAsync(App.Core.Library.LibraryTab.CodesAndBookings));
        commands.Bind("library.tab.receipts", () => model.ChangeLibraryTabAsync(App.Core.Library.LibraryTab.Receipts));
        commands.Bind("library.refresh", model.ApplyLibraryFiltersAsync);
        commands.Bind("library.next", model.NextLibraryPageAsync);
        commands.Bind("library.previous", model.PreviousLibraryPageAsync);
        commands.Bind("library.codes.all", () => model.SetLibraryKindFilterAsync(null));
        commands.Bind("library.codes.verification", () => model.SetLibraryKindFilterAsync(App.Core.Library.LibraryKind.Code));
        commands.Bind("library.codes.shipping", () => model.SetLibraryKindFilterAsync(App.Core.Library.LibraryKind.Tracking));
        commands.Bind("library.codes.bookings", () => model.SetLibraryKindFilterAsync(App.Core.Library.LibraryKind.Booking));
        commands.Bind("library.item.copy", CopyLibraryValueAsync);
        commands.Bind("library.item.open", OpenLibraryValueAsync);
        commands.Bind("library.item.email", () => model.GoToLibrarySourceAsync());
        commands.Bind("library.item.review", model.ReviewLibraryItemAsync);
        commands.Bind("library.receipt.save", model.SaveReceiptEditsAsync);
        commands.Bind("library.item.dismiss", model.DismissLibraryItemAsync);
        commands.Bind("library.code.reveal", () => { model.ToggleCodeReveal(); return Task.CompletedTask; });
        commands.Bind("library.sources.toggle", () => { model.ToggleLibrarySources(); return Task.CompletedTask; });
        commands.Bind("library.receipts.export", ExportReceiptsAsync);
        AttachedToVisualTree += async (_, _) => await model.LoadAsync();
        EventHandler culture = (_, _) => model.RefreshCulture();
        AttachedToVisualTree += (_, _) => ResourceLocalizationService.Shared.CultureChanged += culture;
        DetachedFromVisualTree += (_, _) => ResourceLocalizationService.Shared.CultureChanged -= culture;
    }
    private async void OnCommand(object? sender, RoutedEventArgs e)
    { if ((sender as Button)?.Tag is string command && commands is not null) await commands.ExecuteAsync(command); }
    private void OnChoose(object? sender, RoutedEventArgs e) { if ((sender as Button)?.DataContext is AttachmentOccurrence item) Model.Selected = item; }
    private async void OnSourceCommand(object? sender, RoutedEventArgs e)
    { if ((sender as Button)?.DataContext is App.Core.Library.LibrarySource source) await Model.GoToLibrarySourceAsync(source); }
    private async Task CopyLibraryValueAsync()
    {
        if (Model.SelectedLibraryItem is not { } item || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        var value = item.Kind == App.Core.Library.LibraryKind.Code ? item.Payload.Value : item.Payload.Value ?? item.Payload.Identifier ?? item.Payload.Url;
        if (string.IsNullOrWhiteSpace(value)) return;
        await clipboard.SetTextAsync(value); Model.SetLibraryStatus("LibraryCopied");
    }
    private async Task OpenLibraryValueAsync()
    {
        if (Model.SelectedLibraryItem?.Payload.Url is not { } target || !Uri.TryCreate(target, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || TopLevel.GetTopLevel(this) is not Window owner) return;
        var strings = ResourceLocalizationService.Shared;
        var dialog = new Window { Title = strings.GetString("LibraryOpenProtected"), Width = 560, Height = 250, FlowDirection = owner.FlowDirection };
        var panel = new StackPanel { Spacing = 12, Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = strings.GetString("LibraryProtectedLinkWarning"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        panel.Children.Add(new SelectableTextBlock { Text = uri.AbsoluteUri, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var actions = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 10 };
        var open = new Button { Content = strings.GetString("OpenExternalLink"), IsDefault = false };
        var cancel = new Button { Content = strings.GetString("Close"), IsCancel = true, IsDefault = true };
        Avalonia.Automation.AutomationProperties.SetName(open, strings.GetString("OpenExternalLink"));
        Avalonia.Automation.AutomationProperties.SetName(cancel, strings.GetString("Close"));
        actions.Children.Add(open); actions.Children.Add(cancel); panel.Children.Add(actions); dialog.Content = panel;
        open.Click += (_, _) => dialog.Close(true); cancel.Click += (_, _) => dialog.Close(false);
        if (await dialog.ShowDialog<bool>(owner)) await owner.Launcher.LaunchUriAsync(uri);
    }
    private async Task ExportReceiptsAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner || Model.IsLibraryBusy) return;
        try
        {
            var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = "waraka-receipts.csv", Title = ResourceLocalizationService.Shared.GetString("LibraryExportCsv") });
            if (file is null) return;
            var bytes = await Model.ExportReceiptsAsync(); await using var stream = await file.OpenWriteAsync(); await stream.WriteAsync(bytes); Model.SetLibraryStatus("LibraryExported");
        }
        catch { Model.SetLibraryStatus("StatusError"); }
    }
    private Task SaveAsync() => TransferAsync(false);
    private Task OpenAsync() => TransferAsync(true);
    private async Task TransferAsync(bool opening)
    {
        if (choosing || Model.IsBusy || handoff is null || Model.Selected is not { } item || TopLevel.GetTopLevel(this) is not Window owner) return;
        choosing = true;
        operation = new CancellationTokenSource();
        try
        {
            string? path = null;
            if (!opening)
            {
                var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = AttachmentNames.Safe(item.FileName), Title = ResourceLocalizationService.Shared.GetString("AttachmentSave"), ShowOverwritePrompt = true });
                if (file is null || operation.IsCancellationRequested) return;
                path = file.TryGetLocalPath();
                if (path is null) { Model.SetStatus("AttachmentLocalDestinationRequired"); return; }
            }
            await Model.HandoffAsync(item, handoff, path, prompt => ConfirmAsync(owner, item, prompt, operation.Token), async checkedPath =>
            {
                if (operation.IsCancellationRequested) return false;
                var file = await owner.StorageProvider.TryGetFileFromPathAsync(checkedPath);
                return file is not null && !operation.IsCancellationRequested && await owner.Launcher.LaunchFileAsync(file);
            }, operation.Token);
        }
        catch (OperationCanceledException) { Model.SetStatus("StatusReady"); }
        catch { Model.SetStatus("AttachmentUnavailable"); }
        finally { operation.Dispose(); operation = null; choosing = false; }
    }

    internal static async Task<bool> ConfirmAsync(Window owner, AttachmentOccurrence item, AttachmentHandoffPrompt prompt, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var strings = ResourceLocalizationService.Shared;
        var action = strings.GetString(prompt.Opening ? "AttachmentOpen" : "AttachmentSave");
        var dialog = new Window { Title = action, Width = 540, Height = 320, FlowDirection = owner.FlowDirection };
        var proceed = new Button { Content = action };
        var cancel = new Button { Content = strings.GetString("Close"), IsCancel = true, IsDefault = true };
        Avalonia.Automation.AutomationProperties.SetName(proceed, action);
        Avalonia.Automation.AutomationProperties.SetName(cancel, strings.GetString("Close"));
        var panel = new StackPanel { Spacing = 12 };
        void Add(string text) => panel.Children.Add(new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        Add(AttachmentNames.Safe(item.FileName));
        if (prompt.Opening) { Add(strings.GetString("AttachmentCheckedOpenWarning")); Add(strings.GetString("AttachmentScannerUnavailable")); }
        if (prompt.SaveOnly) Add(strings.GetString("AttachmentSaveOnlyWarning"));
        if (prompt.OriginUnavailable) Add(strings.GetString("AttachmentOriginSaveWarning"));
        if (!prompt.Opening && prompt.NativeConfirmationRequired) Add(strings.GetString("AttachmentNativeConfirmation"));
        var actions = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 12, 0, 0) };
        actions.Children.Add(proceed); actions.Children.Add(cancel);
        var layout = new DockPanel { Margin = new Thickness(20) }; DockPanel.SetDock(actions, Dock.Bottom);
        layout.Children.Add(actions); layout.Children.Add(new ScrollViewer { Content = panel }); dialog.Content = layout;
        dialog.Opened += (_, _) => cancel.Focus();
        proceed.Click += (_, _) => dialog.Close(true); cancel.Click += (_, _) => dialog.Close(false);
        using var registration = token.Register(() => Avalonia.Threading.Dispatcher.UIThread.Post(() => dialog.Close(false)));
        return await dialog.ShowDialog<bool>(owner) && !token.IsCancellationRequested;
    }
}
