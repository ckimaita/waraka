using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using App.UI.Mail;
using App.UI.Localization;

namespace App.UI.Shell;

public partial class MailPlaceholderView : UserControl
{
    public static readonly Avalonia.StyledProperty<QuickReplyViewModel?> QuickReplyProperty = Avalonia.AvaloniaProperty.Register<MailPlaceholderView, QuickReplyViewModel?>(nameof(QuickReply));
    public QuickReplyViewModel? QuickReply { get => GetValue(QuickReplyProperty); set => SetValue(QuickReplyProperty, value); }
    public MailPlaceholderView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => ApplyLayout();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ReadMailViewModel model) model.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ReadMailViewModel.SelectedMessage)) ApplyLayout(); };
        };
        AttachedToVisualTree += async (_, _) =>
        {
            if (DataContext is ReadMailViewModel vm)
            {
                await vm.LoadFoldersAsync();
            }
        };
    }

    private double mailboxWidth = 220, headerWidth = 360, compactHeaderWidth = 260;
    private void OnSplitterChanged(object? sender, Avalonia.Input.VectorEventArgs e) => RememberWidths();
    private void OnSplitterKeyUp(object? sender, Avalonia.Input.KeyEventArgs e) => RememberWidths();
    private void RememberWidths()
    {
        if (Bounds.Width >= 900) mailboxWidth = MailPanes.ColumnDefinitions[0].Width.Value;
        if (Bounds.Width >= 900) headerWidth = MailPanes.ColumnDefinitions[2].Width.Value;
        else if (Bounds.Width >= 650) compactHeaderWidth = MailPanes.ColumnDefinitions[2].Width.Value;
        ApplyLayout();
    }
    public void FocusMailboxDivider() { if (MailboxSplitter.IsVisible) MailboxSplitter.Focus(); }
    public void FocusHeaderDivider() { if (HeaderSplitter.IsVisible) HeaderSplitter.Focus(); }
    public void ResetPaneWidths() { mailboxWidth = 220; headerWidth = 360; compactHeaderWidth = 260; ApplyLayout(); }
    private void ApplyLayout()
    {
        var width = Bounds.Width;
        var wide = width >= 900;
        var single = width < 650;
        var reading = (DataContext as ReadMailViewModel)?.SelectedMessage is not null;
        var folders = wide ? Math.Clamp(mailboxWidth, 160, width - 240 - 240 - 12) : 0;
        var headers = single ? 0 : Math.Clamp(wide ? headerWidth : compactHeaderWidth, 240, width - folders - 240 - (wide ? 12 : 6));
        SetColumn(0, new GridLength(folders), wide ? 160 : 0, wide ? width - headers - 252 : double.PositiveInfinity);
        SetColumn(1, new GridLength(wide ? 6 : 0));
        SetColumn(2, single ? (reading ? new GridLength(0) : GridLength.Star) : new GridLength(headers), single ? 0 : 240, single ? double.PositiveInfinity : width - folders - 240 - (wide ? 12 : 6));
        SetColumn(3, new GridLength(single ? 0 : 6));
        SetColumn(4, single && !reading ? new GridLength(0) : GridLength.Star, single ? 0 : 240);
        foreach (var child in MailPanes.Children) child.IsVisible = MailPanes.ColumnDefinitions[Grid.GetColumn(child)].Width.Value != 0;
    }
    private void SetColumn(int index, GridLength width, double minimum = 0, double maximum = double.PositiveInfinity)
    {
        var column = MailPanes.ColumnDefinitions[index];
        column.MinWidth = minimum; column.MaxWidth = maximum; column.Width = width;
    }

    private async void OnNewMessageClicked(object? sender, RoutedEventArgs e)
    {
        if (this.FindAncestorOfType<ShellView>() is ShellView shellView && shellView.DataContext is ShellViewModel shellViewModel)
        {
            await shellViewModel.Commands.ExecuteAsync("compose.open");
        }
    }

    public Task OpenPendingLinkAsync() => MessageReader.OpenPendingLinkAsync();
    public async Task CopyVerificationCodeAsync()
    {
        if (DataContext is not ReadMailViewModel model || string.IsNullOrWhiteSpace(model.VerificationCode) || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(model.VerificationCode);
    }
    public async Task PrintAsync()
    {
        if (DataContext is not ReadMailViewModel model || !model.HasLoadedBody || model.SelectedMessage is not { } message || model.SelectedMessageBody is not { } body ||
            TopLevel.GetTopLevel(this) is not Window owner || MessageReader.DocumentPolicy is not { } policy) return;
        try
        {
            var document = await Task.Run(() => MessagePrintDocument.Create(message, body, policy, ResourceLocalizationService.Shared));
            if (model.SelectedMessage?.Id != message.Id || !ReferenceEquals(model.SelectedMessageBody, body)) return;
            await new MessagePrintWindow(document) { FlowDirection = owner.FlowDirection }.ShowDialog(owner);
        }
        catch { model.ReportPrintUnavailable(); }
    }
    public void FocusQuickReply() { MessageAttachments.IsExpanded = false; QuickReplyEditor.Focus(); }
    public async Task CopySenderAsync(bool name)
    {
        if (DataContext is not ReadMailViewModel model) return;
        var text = name ? model.SenderName : model.SenderAddress;
        if (!string.IsNullOrWhiteSpace(text) && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(text);
    }

    private async Task ExecuteAsync(string id)
    {
        if (this.FindAncestorOfType<ShellView>()?.DataContext is ShellViewModel shell) await shell.Commands.ExecuteAsync(id);
    }
    private async void OnLoadMoreClicked(object? sender, RoutedEventArgs e) => await ExecuteAsync("mail.more");
    private async void OnAlwaysShowImagesClicked(object? sender, RoutedEventArgs e) => await ExecuteAsync("mail.images.sender");
    private async void OnShowImagesClicked(object? sender, RoutedEventArgs e) => await ExecuteAsync("mail.images.once");
    private async void OnActionClicked(object? sender, RoutedEventArgs e) { if ((sender as Button)?.Tag is string id) await ExecuteAsync(id); }
    private void OnMessagesSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is ReadMailViewModel vm && sender is ListBox list) vm.SelectedIds = list.SelectedItems?.OfType<App.Core.Mail.MailMessage>().Select(m => m.Id).ToArray() ?? [];
    }
}
