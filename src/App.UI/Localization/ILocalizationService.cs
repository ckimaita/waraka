using System.Globalization;

namespace App.UI.Localization;

public interface ILocalizationService
{
    CultureInfo CurrentCulture { get; }
    event EventHandler? CultureChanged;
    string GetString(string key);
    void SetCulture(CultureInfo culture);
}
