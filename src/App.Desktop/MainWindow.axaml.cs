using App.UI.Shell;
using Avalonia.Controls;

namespace App.Desktop;

public partial class MainWindow : Window
{
	public MainWindow(ShellViewModel viewModel)
	{
		InitializeComponent();
		DataContext = viewModel;
	}
}
