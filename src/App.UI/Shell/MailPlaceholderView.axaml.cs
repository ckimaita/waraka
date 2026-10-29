using Avalonia.Controls;
using Avalonia.Interactivity;
using App.UI.Mail;

namespace App.UI.Shell;

public partial class MailPlaceholderView : UserControl
{
	public MailPlaceholderView()
	{
		InitializeComponent();
		AttachedToVisualTree += async (_, _) =>
		{
			if (DataContext is ReadMailViewModel vm)
			{
				await vm.LoadFoldersAsync();
			}
		};
	}

	private async void OnLoadMoreClicked(object? sender, RoutedEventArgs e)
	{
		if (DataContext is ReadMailViewModel vm)
		{
			await vm.LoadMoreAsync();
		}
	}

	private async void OnAlwaysShowImagesClicked(object? sender, RoutedEventArgs e)
	{
		if (DataContext is ReadMailViewModel vm)
		{
			vm.AlwaysLoadRemoteImagesForSender = true;
			await vm.LoadBodyAsync(vm.SelectedMessage?.Id);
		}
	}

	private async void OnShowImagesClicked(object? sender, RoutedEventArgs e)
	{
		if (DataContext is ReadMailViewModel vm)
		{
			vm.BlockRemoteImages = false;
			await vm.LoadBodyAsync(vm.SelectedMessage?.Id);
		}
	}
}
