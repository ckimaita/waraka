using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace App.UI.Styles;

public partial class ThemeTokens : ResourceDictionary
{
    public ThemeTokens() => AvaloniaXamlLoader.Load(this);
}
