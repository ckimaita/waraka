using App.UI.Mail;
using App.UI.Compose;
using App.UI.Localization;
using Avalonia.Controls;
using App.Core.Mail;
using System.ComponentModel;

namespace App.UI.Shell;

public sealed class ShellViewModel
{
	public ShellNavigationModel Navigation { get; } = new();
	public ReadMailViewModel ReadMail { get; }
	public Control ActiveView { get; private set; }
	private readonly ILocalizationService localization;

	public ShellViewModel(ReadMailViewModel readMailViewModel, MailPlaceholderView mailView, AttachmentsPlaceholderView attachmentsView, ComposeView composeView, DeferredDestinationView deferredView, ILocalizationService localization)
	{
		this.localization = localization;
		localization.CultureChanged += (_, _) => PropertyChanged?.Invoke(this, new(nameof(StatusText)));
		ReadMail = readMailViewModel;
		ReadMail.PropertyChanged += OnReadMailPropertyChanged;
		mailView.DataContext = readMailViewModel;
		ActiveView = mailView;
		this.mailView = mailView;
		this.attachmentsView = attachmentsView;
		this.composeView = composeView;
		this.deferredView = deferredView;
	}

	public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

	public string StatusText => ReadMail.State.Status switch
	{
		ReadMailStatus.Loading => localization.GetString("StatusLoading"),
		ReadMailStatus.Offline => localization.GetString("StatusOffline"),
		ReadMailStatus.Error => localization.GetString("StatusError"),
		ReadMailStatus.Partial => localization.GetString("StatusPartial"),
		_ => localization.GetString("StatusReady"),
	};

	private void OnReadMailPropertyChanged(object? sender, PropertyChangedEventArgs args)
	{
		if (args.PropertyName is nameof(ReadMailViewModel.State) or nameof(ReadMailViewModel.LastUpdated))
		{
			PropertyChanged?.Invoke(this, new(nameof(StatusText)));
		}
	}

	private readonly MailPlaceholderView mailView;
	private readonly AttachmentsPlaceholderView attachmentsView;
	private readonly ComposeView composeView;
	private readonly DeferredDestinationView deferredView;

	public void Navigate(ShellDestination destination)
	{
		if (!Navigation.TryNavigate(destination)) return;
		ActiveView = destination switch
		{
			ShellDestination.Mail => mailView,
			ShellDestination.Attachments => attachmentsView,
			ShellDestination.Compose => composeView,
			_ => deferredView,
		};
	}
}
