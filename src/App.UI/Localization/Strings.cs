using System.Globalization;
using System.Resources;

namespace App.UI.Localization;

internal static class Strings
{
    private static readonly ResourceManager resourceManager = new("App.UI.Localization.Strings", typeof(Strings).Assembly);

    public static ResourceManager ResourceManager => resourceManager;

    public static string AppName => resourceManager.GetString(nameof(AppName), CultureInfo.CurrentUICulture) ?? "Waraka";
    public static string CommandHelp => resourceManager.GetString(nameof(CommandHelp), CultureInfo.CurrentUICulture) ?? "Help";
}
