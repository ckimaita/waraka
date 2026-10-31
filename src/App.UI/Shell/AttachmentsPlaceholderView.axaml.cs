using App.Core.Mail;
using App.UI.Attachments;
using App.UI.Commands;
using App.UI.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace App.UI.Shell;

public partial class AttachmentsPlaceholderView : UserControl
{
    private readonly CommandRegistry? commands;
    private AttachmentsViewModel Model => (AttachmentsViewModel)DataContext!;
    public AttachmentsPlaceholderView() => InitializeComponent();
    public AttachmentsPlaceholderView(AttachmentsViewModel model, CommandRegistry commands) : this()
    {
        this.commands = commands; DataContext = model;
        commands.Bind("att.refresh", () => model.LoadAsync()); commands.Bind("att.next", model.NextAsync); commands.Bind("att.previous", model.PreviousAsync);
        commands.Bind("att.view.list", () => model.ChangeViewAsync("list")); commands.Bind("att.view.grid", () => model.ChangeViewAsync("grid")); commands.Bind("att.view.sender", () => model.ChangeViewAsync("sender"));
        commands.Bind("att.email", model.OpenMessageAsync); commands.Bind("att.save", SaveAsync); commands.Bind("att.open", OpenAsync);
        commands.Bind("att.message.clear", model.ClearMessageFilterAsync);
        commands.Bind("att.preview", model.PreviewAsync);
        commands.Bind("att.layout.filters", () => { FilterSplitter.Focus(); return Task.CompletedTask; });
        AttachedToVisualTree += async (_, _) => await model.LoadAsync();
        EventHandler culture = (_, _) => model.RefreshCulture();
        AttachedToVisualTree += (_, _) => ResourceLocalizationService.Shared.CultureChanged += culture;
        DetachedFromVisualTree += (_, _) => ResourceLocalizationService.Shared.CultureChanged -= culture;
    }
    private async void OnCommand(object? sender, RoutedEventArgs e)
    { if ((sender as Button)?.Tag is string command && commands is not null) await commands.ExecuteAsync(command); }
    private void OnChoose(object? sender, RoutedEventArgs e) { if ((sender as Button)?.DataContext is AttachmentOccurrence item) Model.Selected = item; }
    private async Task SaveAsync()
    {
        if (Model.Selected is not { } item || TopLevel.GetTopLevel(this) is not { } owner) return;
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = AttachmentNames.Safe(item.FileName), Title = ResourceLocalizationService.Shared.GetString("AttachmentSave"), ShowOverwritePrompt = true });
        if (file is null) return;
        try { await using var destination = await file.OpenWriteAsync(); destination.SetLength(0); await Model.ExportAsync(destination); }
        catch { Model.SetStatus("AttachmentUnavailable"); }
    }
    private async Task OpenAsync()
    {
        if (Model.Selected is not { } item || TopLevel.GetTopLevel(this) is not Window owner) return;
        var strings = ResourceLocalizationService.Shared;
        var dialog = new Window { Title = strings.GetString("AttachmentOpen"), Width = 520, Height = 240, FlowDirection = owner.FlowDirection };
        var open = new Button { Content = strings.GetString("AttachmentOpen") }; var cancel = new Button { Content = strings.GetString("Close") };
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = strings.GetString("AttachmentOpenWarning"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = AttachmentNames.Safe(item.FileName), TextWrapping = Avalonia.Media.TextWrapping.Wrap }); panel.Children.Add(open); panel.Children.Add(cancel); dialog.Content = panel;
        open.Click += (_, _) => dialog.Close(true); cancel.Click += (_, _) => dialog.Close(false);
        if (!await dialog.ShowDialog<bool>(owner)) return;
        var directory = Path.Combine(Path.GetTempPath(), "waraka-open-" + Guid.NewGuid().ToString("N"));
        try
        {
            await Task.Run(() => { Directory.CreateDirectory(directory); if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); });
            var path = Path.Combine(directory, AttachmentNames.Safe(item.FileName));
            await using (var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true)) await Model.ExportAsync(destination);
            var file = await owner.StorageProvider.TryGetFileFromPathAsync(path);
            if (file is null || !await owner.Launcher.LaunchFileAsync(file)) Model.SetStatus("AttachmentUnavailable");
        }
        catch { Model.SetStatus("AttachmentUnavailable"); }
    }
}
