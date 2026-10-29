using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;

namespace App.UI.Localization;

public sealed class LocExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding(nameof(ResourceLocalizationService.CurrentCulture))
        {
            Source = ResourceLocalizationService.Shared,
            Mode = BindingMode.OneWay,
            Converter = new LocalizedTextConverter(key)
        };
    private sealed class LocalizedTextConverter(string resourceKey) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => ResourceLocalizationService.Shared.GetString(resourceKey);
        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
