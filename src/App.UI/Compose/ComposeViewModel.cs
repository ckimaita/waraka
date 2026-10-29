using System.ComponentModel;
using System.Runtime.CompilerServices;
using App.Core.Accounts;
using App.Core.Mail;

namespace App.UI.Compose;

public sealed class ComposeViewModel(IComposeService composeService, IActiveAccountScope accountScope) : INotifyPropertyChanged
{
	private string to = "";
	private string cc = "";
	private string bcc = "";
	private string subject = "";
	private string body = "";
	private string status = "";
	private bool isBusy;

	public string To { get => to; set => Set(ref to, value); }
	public string Cc { get => cc; set => Set(ref cc, value); }
	public string Bcc { get => bcc; set => Set(ref bcc, value); }
	public string Subject { get => subject; set => Set(ref subject, value); }
	public string Body { get => body; set => Set(ref body, value); }
	public string Status { get => status; private set => Set(ref status, value); }
	public bool IsBusy { get => isBusy; private set => Set(ref isBusy, value); }

	public event PropertyChangedEventHandler? PropertyChanged;

	public async Task SaveAsync(CancellationToken cancellationToken = default)
	{
		if (IsBusy) return;
		if (string.IsNullOrWhiteSpace(To))
		{
			Status = "At least one recipient is required.";
			return;
		}
		IsBusy = true;
		try
		{
			await composeService.SaveToOutboxAsync(new ComposeDraft(accountScope.AccountId, To, Cc, Bcc, Subject, Body), cancellationToken);
			Status = "Saved to outbox";
		}
		catch (ArgumentException exception)
		{
			Status = exception.Message;
		}
		finally
		{
			IsBusy = false;
		}
	}

	private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
	{
		if (EqualityComparer<T>.Default.Equals(field, value)) return;
		field = value;
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
	}
}
