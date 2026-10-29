using Avalonia.Controls;
using Avalonia.Interactivity;

namespace App.UI.Shell;

public partial class ShellView : UserControl
{
	public ShellView()
	{
		InitializeComponent();
	}

	private void OnNavigationClick(object? sender, RoutedEventArgs e)
	{
		if (DataContext is not ShellViewModel viewModel || sender is not Button { DataContext: ShellNavigationItem item }) return;
		viewModel.Navigate(item.Destination);
	}
}
