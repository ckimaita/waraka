using App.UI.Commands;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace App.UI.Compose;

public partial class ComposeView : UserControl
{
    public KeymapRuntime? Keymap { get; set; }
    public CommandRegistry Commands { get; } = new();
    public ComposeView()
    {
        InitializeComponent();
        EventHandler changed = (_, _) => { if (DataContext is ComposeViewModel vm) vm.RefreshCulture(); };
        AttachedToVisualTree += (_, _) => Localization.ResourceLocalizationService.Shared.CultureChanged += changed;
        DetachedFromVisualTree += (_, _) => Localization.ResourceLocalizationService.Shared.CultureChanged -= changed;
        Commands.Register(new("commands.show", "CommandBar", "main"));
        Commands.Register(new("help.show", "CommandHelp", "main"));
        Commands.Bind("commands.show", () => { if (TopLevel.GetTopLevel(this) is Window owner) CommandPalette.Show(owner, Commands, Keymap); return Task.CompletedTask; });
        Commands.Bind("help.show", () => Commands.ExecuteAsync("commands.show"));
        Commands.Register(new("compose.send", "ComposeSend", "compose"));
        Commands.Register(new("compose.undo", "ComposeUndo", "compose"));
        Commands.Register(new("compose.draft.save", "SaveDraft", "compose"));
        Commands.Register(new("compose.discard", "DiscardDraft", "compose"));
        Commands.Bind("compose.draft.save", () => DataContext is ComposeViewModel vm ? vm.SaveDraftAsync() : Task.CompletedTask);
        Commands.Bind("compose.discard", async () =>
        {
            if (!await ConfirmDiscardAsync()) return;
            if (DataContext is ComposeViewModel vm) await vm.DiscardAsync();
            (TopLevel.GetTopLevel(this) as Window)?.Close();
        });
        Commands.Bind("compose.send", () => DataContext is ComposeViewModel vm ? vm.SaveAsync() : Task.CompletedTask);
        Commands.Bind("compose.undo", () => DataContext is ComposeViewModel vm ? vm.UndoAsync() : Task.CompletedTask);
        KeyDown += async (_, e) =>
        {
            var editing = e.Source is TextBox || (e.Source as Avalonia.Visual)?.FindAncestorOfType<TextBox>() is not null;
            var id = Keymap?.Resolve(e, "compose", editing);
            if (id is not null) { e.Handled = true; await Commands.ExecuteAsync(id); }
        };
    }
    private async Task<bool> ConfirmDiscardAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return false;
        var strings = Localization.ResourceLocalizationService.Shared;
        var dialog = new Window { Title = strings.GetString("DiscardDraft"), Width = 460, Height = 200 };
        var confirm = new Button { Content = strings.GetString("DiscardDraft") };
        var cancel = new Button { Content = strings.GetString("Close") };
        var panel = new StackPanel { Margin = new Avalonia.Thickness(20), Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = strings.GetString("ConfirmDiscardDraft"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        panel.Children.Add(confirm); panel.Children.Add(cancel); dialog.Content = panel;
        confirm.Click += (_, _) => dialog.Close(true); cancel.Click += (_, _) => dialog.Close(false);
        return await dialog.ShowDialog<bool>(owner);
    }
    private async void OnDraftClicked(object? sender, RoutedEventArgs e) => await Commands.ExecuteAsync("compose.draft.save");
    private async void OnDiscardClicked(object? sender, RoutedEventArgs e) => await Commands.ExecuteAsync("compose.discard");
    private async void OnUndoClicked(object? sender, RoutedEventArgs e) => await Commands.ExecuteAsync("compose.undo");
    private async void OnSaveClicked(object? sender, RoutedEventArgs e) => await Commands.ExecuteAsync("compose.send");
}
