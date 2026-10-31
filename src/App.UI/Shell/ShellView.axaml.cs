using Avalonia.Controls;
using Avalonia.Interactivity;

namespace App.UI.Shell;

public partial class ShellView : UserControl
{
    public ShellView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => SyncAppearance();
        PropertyChanged += (_, args) => { if (args.Property.Name == nameof(ActualThemeVariant)) SyncAppearance(); };
        SizeChanged += (_, args) =>
        {
            if (DataContext is ShellViewModel viewModel)
            {
                viewModel.Navigation.SetAvailableWidth(args.NewSize.Width);
            }
        };
    }

    private void SyncAppearance() => AppearanceSwitch.IsChecked = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
    private async void OnAppearanceClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel model)
            await model.Commands.ExecuteAsync(AppearanceSwitch.IsChecked == true ? "theme.dark" : "theme.light");
    }
    private async void OnNavigationClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ShellViewModel viewModel || sender is not Button { DataContext: ShellNavigationItem item }) return;
        await viewModel.Commands.ExecuteAsync(item.CommandId);
    }
}
