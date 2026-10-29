using System.Globalization;
using System.Resources;

namespace App.UI.Localization;

public sealed class ResourceLocalizationService : ILocalizationService
{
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
		return resourceManager.GetString(key, currentCulture) ?? key;
	}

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
	}
}
