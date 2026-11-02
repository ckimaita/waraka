using App.UI.Shell;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using App.UI.Commands;

namespace App.Desktop;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    public MainWindow(ShellViewModel viewModel, KeymapRuntime keys, global::App.Sync.ISyncProgressStream progress, global::App.Sync.IJobQueue jobs, global::App.Sync.DurableJobState failures, global::App.Core.Accounts.IActiveAccountScope activeAccount, global::App.Core.Mail.IComposeService composer, global::App.Core.Storage.IAppPreferences preferences) : this()
    {
        DataContext = viewModel;
        foreach (var theme in new[] { "system", "light", "dark" })
        {
            var choice = theme;
            viewModel.Commands.Bind("theme." + choice, async () => { await preferences.SetThemeAsync(choice); global::App.UI.Styles.ThemePreference.Apply(choice); });
        }
        viewModel.Commands.Bind("theme.cycle", async () =>
        {
            var next = global::App.UI.Styles.ThemePreference.Current switch { "system" => "light", "light" => "dark", _ => "system" };
            await preferences.SetThemeAsync(next); global::App.UI.Styles.ThemePreference.Apply(next);
        });
        viewModel.Commands.Bind("mail.search", () => { viewModel.Navigate(global::App.UI.Shell.ShellDestination.Mail); var search = this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(c => c.Name == "MailSearch"); search?.Focus(); search?.SelectAll(); return Task.CompletedTask; });
        viewModel.Commands.Bind("compose.drafts", async () =>
        {
            if (activeAccount.AccountId is not { } id) return;
            var strings = global::App.UI.Localization.ResourceLocalizationService.Shared;
            var saved = await composer.ListDraftsAsync(id);
            var list = new ListBox { ItemsSource = saved.Select(d => new DraftChoice(d, string.IsNullOrWhiteSpace(d.Draft.Subject) ? strings.GetString("UntitledDraft") : d.Draft.Subject)).ToArray() };
            var picker = new Window { Title = strings.GetString("OpenDrafts"), Width = 560, Height = 460, Content = list };
            viewModel.Commands.Bind("compose.draft.open", () => { if (list.SelectedItem is DraftChoice selected) { picker.Close(); viewModel.OpenDraft(selected.Draft); } return Task.CompletedTask; });
            list.DoubleTapped += async (_, _) => await viewModel.Commands.ExecuteAsync("compose.draft.open");
            picker.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await viewModel.Commands.ExecuteAsync("compose.draft.open"); else if (e.Key == Key.Escape) picker.Close(); };
            picker.Closed += (_, _) => viewModel.Commands.Unbind("compose.draft.open");
            picker.Show(this);
        });
        viewModel.Commands.Bind("mail.refresh", async () =>
        {
            if (activeAccount.AccountId is not { } id) { await viewModel.ReadMail.LoadFoldersAsync(); return; }
            var key = $"account:{id}";
            await failures.ResetAccountAsync(id, CancellationToken.None);
            viewModel.UpdateSyncStatus("queued");
            await jobs.EnqueueAsync(new(key, id, global::App.Sync.SyncJobKind.Account));
        });
        var lifetime = new CancellationTokenSource();
        Closed += (_, _) => lifetime.Cancel();
        Opened += async (_, _) =>
        {
            try
            {
                await foreach (var update in progress.ReadAllAsync(lifetime.Token))
                {
                    viewModel.UpdateAccountSyncStatus(update.AccountId, update.Stage, update.ErrorKind, update.JobKey);
                    if (!update.JobKey.StartsWith("account:", StringComparison.Ordinal)) continue;
                    if (update.AccountId != activeAccount.AccountId) continue;
                    viewModel.UpdateSyncStatus(update.Stage);
                    if (update.Stage is "completed" or "folders")
                    {
                        await viewModel.ReadMail.LoadFoldersAsync(lifetime.Token);
                        if (update.Stage == "completed" && viewModel.ReadMail.SelectedFolder is { } folder) await viewModel.ReadMail.LoadAsync(folder.Id, lifetime.Token, preferredMessageId: viewModel.ReadMail.SelectedMessage?.Id);
                    }
                }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        };
        viewModel.Commands.Bind("commands.show", () => { CommandPalette.Show(this, viewModel.Commands, keys); return Task.CompletedTask; });
        viewModel.Commands.Bind("help.show", () => { CommandPalette.Show(this, viewModel.Commands, keys); return Task.CompletedTask; });
        KeyDown += async (_, e) =>
        {
            var editing = e.Source is TextBox || (e.Source as Avalonia.Visual)?.FindAncestorOfType<TextBox>() is not null;
            var context = viewModel.Navigation.SelectedDestination switch { ShellDestination.Attachments => "attachments", ShellDestination.Settings => "account", ShellDestination.Calendar => "calendar", ShellDestination.Contacts => "contacts", _ => "index" };
            var command = keys.Resolve(e, context, editing);
            if (command is null) return;
            e.Handled = true; await viewModel.Commands.ExecuteAsync(command);
        };
        viewModel.ComposeRequested += view =>
        {
            var compose = new Window { Title = global::App.UI.Localization.ResourceLocalizationService.Shared.GetString("Compose"), Width = 800, Height = 650, Content = view };
            compose.Closing += async (_, args) =>
            {
                if (view.DataContext is not global::App.UI.Compose.ComposeViewModel vm || vm.CanClose) return;
                args.Cancel = true; if (await vm.PrepareCloseAsync()) compose.Close();
            };
            compose.Show(this);
        };
    }
    private sealed record DraftChoice(global::App.Core.Mail.LocalComposeDraft Draft, string Label) { public override string ToString() => Label; }
}
