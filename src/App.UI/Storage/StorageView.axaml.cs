using App.Core.Storage;
using App.UI.Commands;
using App.UI.Localization;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace App.UI.Storage;

public partial class StorageView : UserControl
{
    private readonly IStorageMaintenance storage = null!;
    private readonly App.Core.Mail.IOutboxReviewService outbox = null!;
    private long? selectedOutgoing;
    private readonly CommandRegistry commands = null!;
    public StorageView() { InitializeComponent(); IsEnabled = false; }
    public StorageView(IStorageMaintenance storage, CommandRegistry commands, IAppPreferences preferences, App.Core.Mail.IOutboxReviewService outbox, Accounts.AccountSetupView? accounts = null) : this()
    {
        this.outbox = outbox;
        AccountsContent.Content = accounts;
        this.storage = storage; this.commands = commands; IsEnabled = true;
        commands.Bind("storage.refresh", RefreshAsync);
        commands.Bind("outbox.recover", () => RunAsync(async () =>
        {
            if (selectedOutgoing is not { } id) return "ChooseOutgoingItem";
            await outbox.RecoverAsDraftAsync(id); return "OutgoingRecovered";
        }));
        commands.Bind("storage.integrity", () => RunAsync(async () => await storage.CheckIntegrityAsync() ? "StorageHealthy" : "StorageCorrupt"));
        commands.Bind("storage.vacuum", () => RunAsync(async () => { await storage.VacuumAsync(); return "StorageCompacted"; }));
        commands.Bind("settings.theme", async () =>
        {
            var value = ThemePicker.SelectedIndex switch { 1 => "light", 2 => "dark", _ => "system" };
            await preferences.SetThemeAsync(value); global::App.UI.Styles.ThemePreference.Apply(value);
        });
        commands.Bind("settings.language", async () =>
        {
            if (LanguagePicker.SelectedItem is System.Globalization.CultureInfo culture)
            {
                await preferences.SetCultureAsync(culture.Name); ResourceLocalizationService.Shared.SetCulture(culture); await RefreshAsync();
            }
        });
        AttachedToVisualTree += async (_, _) =>
        {
            ThemePicker.SelectedIndex = global::App.UI.Styles.ThemePreference.Current switch { "light" => 1, "dark" => 2, _ => 0 };
            var cultures = await ResourceLocalizationService.Shared.FindCulturesAsync(); LanguagePicker.ItemsSource = cultures;
            LanguagePicker.SelectedItem = cultures.FirstOrDefault(c => c.Name == ResourceLocalizationService.Shared.CurrentCulture.Name);
            await RefreshAsync();
        };
    }
    private async Task RefreshAsync()
    {
        try
        {
            var localization = ResourceLocalizationService.Shared;
            OutgoingReview.ItemsSource = (await outbox.ListAsync()).Select(item => new ReviewRow(item.Id, localization.Format("OutgoingReviewRow", item.Id, item.AccountName))).ToArray();
            Usage.ItemsSource = (await storage.GetUsageAsync()).Select(a => localization.Format("StorageAccountUsage", a.DisplayName, a.MessageCount, a.AttachmentBytes)).ToArray();
        }
        catch { Result.Text = ResourceLocalizationService.Shared.GetString("StatusError"); }
    }
    private async Task RunAsync(Func<Task<string>> operation)
    {
        IsEnabled = false;
        try { Result.Text = ResourceLocalizationService.Shared.GetString(await operation()); await RefreshAsync(); }
        catch { Result.Text = ResourceLocalizationService.Shared.GetString("StatusError"); }
        finally { IsEnabled = true; }
    }
    private sealed record ReviewRow(long Id, string Description);
    private async void OnRecoverOutgoing(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ReviewRow row }) { selectedOutgoing = row.Id; await commands.ExecuteAsync("outbox.recover"); }
    }
    private async void OnThemeChanged(object? sender, SelectionChangedEventArgs e) { if (commands is not null) await commands.ExecuteAsync("settings.theme"); }
    private async void OnLanguageChanged(object? sender, SelectionChangedEventArgs e) => await commands.ExecuteAsync("settings.language");
    private async void OnRefresh(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("storage.refresh");
    private async void OnIntegrity(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("storage.integrity");
    private async void OnVacuum(object? sender, RoutedEventArgs e) => await commands.ExecuteAsync("storage.vacuum");
}
