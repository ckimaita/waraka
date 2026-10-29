using App.Core.Mail;
using App.Core.Providers;
using App.Core.Time;
using NodaTime;

namespace App.UI.Mail;

public sealed class ReadMailViewModel(IReadMailService mailService, IAppClock clock)
{
	private IReadOnlyList<MailMessage> messages = [];
	private int selectedIndex = -1;

	public ReadMailState State { get; private set; } = new(ReadMailStatus.Idle);
	public IReadOnlyList<MailMessage> Messages => messages;
	public MailMessage? SelectedMessage => selectedIndex >= 0 && selectedIndex < messages.Count ? messages[selectedIndex] : null;
	public Instant LastUpdated { get; private set; }

	public async Task LoadAsync(string folderId, CancellationToken cancellationToken = default)
	{
		State = new(ReadMailStatus.Loading);
		try
		{
			messages = await mailService.LoadWindowAsync(new MailWindowRequest(folderId), cancellationToken);
			selectedIndex = messages.Count > 0 ? 0 : -1;
			State = new(messages.Count == 0 ? ReadMailStatus.Partial : ReadMailStatus.Ready, LoadedCount: messages.Count);
			LastUpdated = clock.GetCurrentInstant();
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			State = new(ReadMailStatus.Offline, "The mail service is unavailable.");
		}
		catch (ProviderException exception) when (exception.Kind == ProviderErrorKind.Network)
		{
			State = new(ReadMailStatus.Offline, exception.Message, messages.Count);
		}
		catch (Exception exception)
		{
			State = new(ReadMailStatus.Error, exception.Message, messages.Count);
		}
	}

	public void MoveSelection(int offset)
	{
		if (messages.Count == 0) return;
		selectedIndex = Math.Clamp(selectedIndex + offset, 0, messages.Count - 1);
	}

	public void SelectFirst() => selectedIndex = messages.Count == 0 ? -1 : 0;
	public void SelectLast() => selectedIndex = messages.Count == 0 ? -1 : messages.Count - 1;
}
