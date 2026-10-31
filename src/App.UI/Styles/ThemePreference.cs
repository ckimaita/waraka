using Avalonia;
using Avalonia.Styling;

namespace App.UI.Styles;

public static class ThemePreference
{
    public static string Current { get; private set; } = "system";
    public static void Apply(string? value)
    {
        Current = value is "light" or "dark" ? value : "system";
        if (Application.Current is { } app) app.RequestedThemeVariant = Current switch
        {
            "light" => ThemeVariant.Light,
            "dark" => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }
}
