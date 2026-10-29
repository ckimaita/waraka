using System.Globalization;
using System.Resources;

namespace App.UI.Localization;

public sealed class ResourceLocalizationService : ILocalizationService, System.ComponentModel.INotifyPropertyChanged
{
    public static ResourceLocalizationService Shared { get; } = new();
    public string this[string key] => GetString(key);
    public string Format(string key, params object[] arguments) => SmartFormat.Smart.Format(CurrentCulture, GetString(key), arguments);
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    private readonly ResourceManager resourceManager;
    private CultureInfo currentCulture;

    public ResourceLocalizationService()
    {
        resourceManager = Strings.ResourceManager;
        currentCulture = CultureInfo.CurrentUICulture;
    }

    public CultureInfo CurrentCulture => currentCulture;

    public event EventHandler? CultureChanged;

    public string GetString(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var text = resourceManager.GetString(key, currentCulture) ?? resourceManager.GetString(key, CultureInfo.GetCultureInfo("en-US")) ?? key;
        return currentCulture.Name.Equals("qps-ploc", StringComparison.OrdinalIgnoreCase) ? "[!! " + text + " " + new string('~', text.Length * 2 / 5) + " !!]" : text;
    }

    public Task<IReadOnlyList<CultureInfo>> FindCulturesAsync() => Task.Run<IReadOnlyList<CultureInfo>>(() =>
    {
        var cultures = new List<CultureInfo> { CultureInfo.GetCultureInfo("en-US") };
        foreach (var directory in Directory.EnumerateDirectories(AppContext.BaseDirectory))
        {
            if (!File.Exists(Path.Combine(directory, "App.UI.resources.dll"))) continue;
            try { cultures.Add(CultureInfo.GetCultureInfo(Path.GetFileName(directory))); }
            catch (CultureNotFoundException) { }
        }
        return cultures.OrderBy(c => c.NativeName, StringComparer.CurrentCulture).ToArray();
    });

    public void SetCulture(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (Equals(currentCulture, culture))
        {
            return;
        }

        currentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureChanged?.Invoke(this, EventArgs.Empty);
        PropertyChanged?.Invoke(this, new(nameof(CurrentCulture)));
    }
}
