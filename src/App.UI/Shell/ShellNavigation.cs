namespace App.UI.Shell;

public enum ShellDestination
{
    Mail,
    Calendar,
    Contacts,
    Attachments,
    Settings,
    Compose,
}

public sealed record ShellNavigationItem(
    ShellDestination Destination,
    string LabelKey,
    string CommandId,
    bool IsEnabled) : System.ComponentModel.INotifyPropertyChanged
{
    public bool IsSelected { get; private set; }
    public void Select(bool value) { IsSelected = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); }
    public string Label => Localization.ResourceLocalizationService.Shared.GetString(LabelKey);
    public string Glyph => Localization.ResourceLocalizationService.Shared.GetString(LabelKey + "Glyph");
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public void RefreshLabel() { PropertyChanged?.Invoke(this, new(nameof(Label))); PropertyChanged?.Invoke(this, new(nameof(Glyph))); }
}

public enum ShellLayoutMode
{
    Wide,
    Compact,
}

public sealed class ShellNavigationModel
{
    private readonly IReadOnlyList<ShellNavigationItem> Items;
    public ShellNavigationModel(bool enableContacts = false, bool enableCalendar = false)
    {
        Items =
    [
        new(ShellDestination.Mail, "NavMail", "nav.mail", true),
        new(ShellDestination.Calendar, "NavCalendar", "nav.calendar", enableCalendar),
        new(ShellDestination.Contacts, "NavContacts", "nav.contacts", enableContacts),
        new(ShellDestination.Attachments, "NavAttachments", "nav.attachments", true),
        new(ShellDestination.Settings, "NavSettings", "nav.settings", true),
    ];

        Items[0].Select(true);
    }
    public ShellDestination SelectedDestination { get; private set; } = ShellDestination.Mail;
    public ShellLayoutMode LayoutMode { get; private set; } = ShellLayoutMode.Wide;
    public IReadOnlyList<ShellNavigationItem> Destinations => Items;

    public bool TryNavigate(ShellDestination destination)
    {
        if (destination == ShellDestination.Compose)
        {
            SelectedDestination = destination;
            return true;
        }
        var item = Items.First(candidate => candidate.Destination == destination);
        if (!item.IsEnabled) return false;
        SelectedDestination = destination;
        foreach (var candidate in Items) candidate.Select(candidate.Destination == destination);
        return true;
    }

    public void SetAvailableWidth(double width) => LayoutMode = width < 900 ? ShellLayoutMode.Compact : ShellLayoutMode.Wide;
}
