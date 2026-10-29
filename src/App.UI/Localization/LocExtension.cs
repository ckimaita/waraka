using Avalonia.Markup.Xaml;

namespace App.UI.Localization;

public sealed class LocExtension : MarkupExtension
{
	public LocExtension(string key)
	{
		Key = key;
	}

	public string Key { get; }

	public override object ProvideValue(IServiceProvider serviceProvider)
	{
		var service = serviceProvider.GetService(typeof(ILocalizationService)) as ILocalizationService;
		return service?.GetString(Key) ?? Key;
	}
}
