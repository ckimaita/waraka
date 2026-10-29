using App.UI.Mail;
using Avalonia.Controls;

namespace App.UI.Shell;

public sealed class ShellViewModel
{
	public ShellNavigationModel Navigation { get; } = new();
	public ReadMailViewModel ReadMail { get; }
	public Control ActiveView { get; private set; }
	public string StatusText => "Ready";

	public ShellViewModel(ReadMailViewModel readMailViewModel, MailPlaceholderView mailView, AttachmentsPlaceholderView attachmentsView, DeferredDestinationView deferredView)
	{
		ReadMail = readMailViewModel;
		mailView.DataContext = readMailViewModel;
		ActiveView = mailView;
		this.mailView = mailView;
		this.attachmentsView = attachmentsView;
		this.deferredView = deferredView;
	}

	private readonly MailPlaceholderView mailView;
	private readonly AttachmentsPlaceholderView attachmentsView;
	private readonly DeferredDestinationView deferredView;

	public void Navigate(ShellDestination destination)
	{
		if (!Navigation.TryNavigate(destination)) return;
		ActiveView = destination switch
		{
			ShellDestination.Mail => mailView,
			ShellDestination.Attachments => attachmentsView,
			_ => deferredView,
		};
	}
}
