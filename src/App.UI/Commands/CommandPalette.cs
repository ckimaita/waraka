using App.UI.Localization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;

namespace App.UI.Commands;

public static class CommandPalette
{
    public static void Show(Window owner, CommandRegistry registry, KeymapRuntime? keymap = null)
    {
        var localization = ResourceLocalizationService.Shared;
        var window = new Window { Title = localization.GetString("CommandBar"), FlowDirection = owner.FlowDirection, Width = 560, Height = 460 };
        var search = new TextBox { PlaceholderText = localization.GetString("CommandBar") };
        AutomationProperties.SetName(search, localization.GetString("CommandBar"));
        var list = new ListBox { Margin = new Thickness(0, 12, 0, 0) };
        var available = registry.Commands.Select(c => new Entry(c.Id, localization.GetString(c.DisplayNameKey) + (keymap?.KeysFor(c.Id) is { Length: > 0 } keys ? "  [" + keys + "]" : "") + (registry.CanExecute(c.Id) ? "" : " · " + localization.GetString("CommandUnavailable")), registry.CanExecute(c.Id))).ToArray();
        list.ItemsSource = available;
        search.TextChanged += (_, _) => { list.ItemsSource = available.Where(c => c.Name.Contains(search.Text ?? "", StringComparison.CurrentCultureIgnoreCase)).ToArray(); list.SelectedIndex = 0; };
        var run = new Button { Content = localization.GetString("RunCommand"), Margin = new Thickness(0, 12, 0, 0) };
        run.Classes.Add("accent");
        async Task ExecuteAsync()
        {
            if (list.SelectedItem is not Entry { Enabled: true } entry) return;
            window.Close(); await registry.ExecuteAsync(entry.Id);
        }
        run.Click += async (_, _) => await ExecuteAsync();
        list.DoubleTapped += async (_, _) => await ExecuteAsync();
        window.KeyDown += async (_, e) => { if (e.Key == Key.Escape) window.Close(); else if (e.Key == Key.Enter) await ExecuteAsync(); };
        var panel = new DockPanel { Margin = new Thickness(24) };
        DockPanel.SetDock(search, Dock.Top); DockPanel.SetDock(run, Dock.Bottom);
        panel.Children.Add(search); panel.Children.Add(run); panel.Children.Add(list); window.Content = panel;
        window.Opened += (_, _) => search.Focus(); window.Show(owner);
    }
    private sealed record Entry(string Id, string Name, bool Enabled) { public override string ToString() => Name; }
}
