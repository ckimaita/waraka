using Avalonia.Controls;
using Avalonia.Interactivity;

namespace App.UI.Compose;

public partial class ComposeView : UserControl
{
	public ComposeView() => InitializeComponent();

	private async void OnSaveClicked(object? sender, RoutedEventArgs e)
	{
		if (DataContext is ComposeViewModel viewModel)
		{
			await viewModel.SaveAsync();
		}
	}
}
