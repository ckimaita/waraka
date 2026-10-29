using System.ComponentModel;
using System.Runtime.CompilerServices;
using App.Core.Mail;
using App.Core.Providers;
using App.Core.Time;
using NodaTime;

namespace App.UI.Mail;

public sealed class ReadMailViewModel(IReadMailService mailService, IAppClock clock) : INotifyPropertyChanged
{
	private IReadOnlyList<MailFolder> folders = [];
	private MailFolder? selectedFolder;
	private IReadOnlyList<MailMessage> messages = [];
	private MailMessage? selectedMessage;
	private MailMessageBody? selectedMessageBody;
	private int selectedIndex = -1;
	private bool blockRemoteImages = true;
	private string searchQuery = string.Empty;
	private bool loadingMore;
	private readonly HashSet<string> remoteImageSenders = new(StringComparer.OrdinalIgnoreCase);

	public event PropertyChangedEventHandler? PropertyChanged;

	public ReadMailState State { get; private set; } = new(ReadMailStatus.Idle);

	public IReadOnlyList<MailFolder> Folders
	{
		get => folders;
		private set => SetField(ref folders, value);
	}

	public bool AlwaysLoadRemoteImagesForSender
	{
		get => selectedMessage?.From is { } sender && remoteImageSenders.Contains(sender);
		set
		{
			if (selectedMessage?.From is not { } sender) return;
			if (value) remoteImageSenders.Add(sender);
			else remoteImageSenders.Remove(sender);
			BlockRemoteImages = !value;
			OnPropertyChanged();
		}
	}

	public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
	{
		if (loadingMore || SelectedFolder is null || Messages.Count == 0) return;
		loadingMore = true;
		try
		{
			var additional = await mailService.LoadWindowAsync(
				new MailWindowRequest(SelectedFolder.Id, Messages.Count + 50), cancellationToken);
			if (additional.Count > Messages.Count)
			{
				Messages = additional;
			}
		}
		finally
		{
			loadingMore = false;
		}
	}

	public MailFolder? SelectedFolder
	{
		get => selectedFolder;
		set
		{
			if (SetField(ref selectedFolder, value) && value is not null)
			{
				_ = LoadAsync(value.Id);
			}
		}
	}

	public IReadOnlyList<MailMessage> Messages
	{
		get => messages;
		private set => SetField(ref messages, value);
	}

	public MailMessage? SelectedMessage
	{
		get => selectedMessage;
		set
		{
			if (SetField(ref selectedMessage, value))
			{
				selectedIndex = value is null ? -1 : messages.ToList().IndexOf(value);
				_ = LoadBodyAsync(value?.Id);
			}
		}
	}

	public MailMessageBody? SelectedMessageBody
	{
		get => selectedMessageBody;
		private set => SetField(ref selectedMessageBody, value);
	}

	public bool BlockRemoteImages
	{
		get => blockRemoteImages;
		set
		{
			if (SetField(ref blockRemoteImages, value)) OnPropertyChanged(nameof(AllowRemoteContent));
		}
	}

	public bool AllowRemoteContent => !BlockRemoteImages;

	public string SearchQuery
	{
		get => searchQuery;
		set
		{
			if (SetField(ref searchQuery, value))
			{
				_ = ExecuteSearchAsync(value);
			}
		}
	}

	public Instant LastUpdated { get; private set; }

	public async Task LoadFoldersAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			Folders = await mailService.LoadFoldersAsync(cancellationToken);
			if (Folders.Count > 0 && SelectedFolder is null)
			{
				SelectedFolder = Folders.FirstOrDefault(f => f.IsSelectable) ?? Folders[0];
			}
		}
		catch (Exception exception)
		{
			State = new(ReadMailStatus.Error, exception.Message);
			OnPropertyChanged(nameof(State));
		}
	}

	public async Task LoadAsync(string folderId, CancellationToken cancellationToken = default)
	{
		State = new(ReadMailStatus.Loading);
		OnPropertyChanged(nameof(State));

		try
		{
			Messages = await mailService.LoadWindowAsync(new MailWindowRequest(folderId), cancellationToken);
			selectedIndex = Messages.Count > 0 ? 0 : -1;
			selectedMessage = selectedIndex >= 0 ? Messages[selectedIndex] : null;
			OnPropertyChanged(nameof(SelectedMessage));

			State = new(Messages.Count == 0 ? ReadMailStatus.Partial : ReadMailStatus.Ready, LoadedCount: Messages.Count);
			LastUpdated = clock.GetCurrentInstant();
			OnPropertyChanged(nameof(State));
			OnPropertyChanged(nameof(LastUpdated));

			if (selectedMessage is not null)
			{
				await LoadBodyAsync(selectedMessage.Id, cancellationToken);
			}
			else
			{
				SelectedMessageBody = null;
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			State = new(ReadMailStatus.Offline, "The mail service is unavailable.");
			OnPropertyChanged(nameof(State));
		}
		catch (ProviderException exception) when (exception.Kind == ProviderErrorKind.Network)
		{
			State = new(ReadMailStatus.Offline, exception.Message, Messages.Count);
			OnPropertyChanged(nameof(State));
		}
		catch (Exception exception)
		{
			State = new(ReadMailStatus.Error, exception.Message, Messages.Count);
			OnPropertyChanged(nameof(State));
		}
	}

	public async Task ExecuteSearchAsync(string query, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(query))
		{
			if (SelectedFolder is not null)
			{
				await LoadAsync(SelectedFolder.Id, cancellationToken);
			}
			return;
		}

		State = new(ReadMailStatus.Loading);
		OnPropertyChanged(nameof(State));

		try
		{
			Messages = await mailService.SearchAsync(query, 100, cancellationToken);
			selectedIndex = Messages.Count > 0 ? 0 : -1;
			selectedMessage = selectedIndex >= 0 ? Messages[selectedIndex] : null;
			OnPropertyChanged(nameof(SelectedMessage));

			State = new(ReadMailStatus.Ready, LoadedCount: Messages.Count);
			OnPropertyChanged(nameof(State));

			if (selectedMessage is not null)
			{
				await LoadBodyAsync(selectedMessage.Id, cancellationToken);
			}
			else
			{
				SelectedMessageBody = null;
			}
		}
		catch (Exception exception)
		{
			State = new(ReadMailStatus.Error, exception.Message);
			OnPropertyChanged(nameof(State));
		}
	}

	public async Task LoadBodyAsync(string? messageId, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(messageId))
		{
			SelectedMessageBody = null;
			return;
		}

		try
		{
			SelectedMessageBody = await mailService.LoadBodyAsync(messageId, AlwaysLoadRemoteImagesForSender, cancellationToken);
		}
		catch (Exception)
		{
			SelectedMessageBody = new MailMessageBody(messageId, "Could not load message content.", null, []);
		}
	}

	public void MoveSelection(int offset)
	{
		if (Messages.Count == 0) return;
		selectedIndex = Math.Clamp(selectedIndex + offset, 0, Messages.Count - 1);
		SelectedMessage = Messages[selectedIndex];
	}

	public void SelectFirst()
	{
		if (Messages.Count > 0)
		{
			selectedIndex = 0;
			SelectedMessage = Messages[0];
		}
	}

	public void SelectLast()
	{
		if (Messages.Count > 0)
		{
			selectedIndex = Messages.Count - 1;
			SelectedMessage = Messages[^1];
		}
	}

	private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
	{
		if (EqualityComparer<T>.Default.Equals(field, value)) return false;
		field = value;
		OnPropertyChanged(propertyName);
		return true;
	}

	private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
