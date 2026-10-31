using Avalonia.Controls;
using Avalonia.Interactivity;

namespace App.UI.Shell;

public partial class ShellView : UserControl
{
    public ShellView()
    {
        InitializeComponent();
        SizeChanged += (_, args) =>
        {
            if (DataContext is ShellViewModel viewModel)
            {
                viewModel.Navigation.SetAvailableWidth(args.NewSize.Width);
            }
        };
    }

    private async void OnShellCommand(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel model && sender is Avalonia.Controls.Primitives.TemplatedControl { Tag: string id }) await model.Commands.ExecuteAsync(id);
    }
    private async void OnNavigationClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ShellViewModel viewModel || sender is not Button { DataContext: ShellNavigationItem item }) return;
        await viewModel.Commands.ExecuteAsync(item.CommandId);
    }
}
