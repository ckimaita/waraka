using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using App.UI.Mail;

namespace App.UI.Shell;

public partial class MailPlaceholderView : UserControl
{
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

    private void ApplyLayout()
    {
        var width = Bounds.Width;
        MailPanes.ColumnDefinitions[0].Width = width < 900 ? new GridLength(0) : new GridLength(220);
        var reading = (DataContext as ReadMailViewModel)?.SelectedMessage is not null;
        MailPanes.ColumnDefinitions[1].Width = width < 650 ? (reading ? new GridLength(0) : new GridLength(1, GridUnitType.Star)) : new GridLength(width < 900 ? 260 : 360);
        MailPanes.ColumnDefinitions[2].Width = width < 650 && !reading ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        foreach (var child in MailPanes.Children) child.IsVisible = MailPanes.ColumnDefinitions[Grid.GetColumn(child)].Width.Value != 0;
    }

    private async void OnNewMessageClicked(object? sender, RoutedEventArgs e)
    {
        if (this.FindAncestorOfType<ShellView>() is ShellView shellView && shellView.DataContext is ShellViewModel shellViewModel)
        {
            await shellViewModel.Commands.ExecuteAsync("compose.open");
        }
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
