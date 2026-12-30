using App.Data;
using App.Data.Sqlite;
using App.Core.Mail;
using App.Core.Accounts;
using App.Core.Providers;
using App.Core.Security;
using App.Core.Time;
using App.Core.Platform;
using App.Mail;
using App.Mail.Rendering;
using App.UI.Mail;
using App.UI.Compose;
using App.Desktop.Logging;
using App.Platform.Paths;
using App.Platform.Diagnostics;
using App.Sync;
using App.UI.Commands;
using App.UI.Localization;
using App.UI.Shell;
using Avalonia;
using BusyBee;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;


namespace App.Desktop;

public static class Program
{
    internal static readonly System.Diagnostics.Stopwatch StartupClock;
    internal static readonly System.Collections.Concurrent.ConcurrentDictionary<string, double> StartupStages = new();
    static Program() => StartupClock = System.Diagnostics.Stopwatch.StartNew();
    internal static void RecordStartup(string stage) => StartupStages[stage] = StartupClock.Elapsed.TotalMilliseconds;
    [STAThread]
    public static void Main(string[] args)
    {
        if (args is ["--attachment-trust-worker"] or ["--attachment-inspect-worker"])
        {
            Environment.ExitCode = global::App.Platform.Attachments.AttachmentProtectionWorker.Run(args[0] == "--attachment-inspect-worker");
            return;
        }
        var dataIndex = Array.IndexOf(args, "--data-directory");
        var directory = dataIndex >= 0 && dataIndex + 1 < args.Length ? Path.GetFullPath(args[dataIndex + 1]) : null;
        if (args.Contains("--performance-report") && (directory is null || !File.Exists(Path.Combine(directory, "performance-fixture.txt"))))
            throw new ArgumentException("Performance measurement requires an explicitly generated synthetic fixture directory.");
        if ((args.Contains("--renderer-security") || args.Contains("--reader-usability") || args.Contains("--print-probe") || args.Contains("--reader-lifecycle")) && directory is null) throw new ArgumentException("Native security measurement requires an explicit isolated data directory.");
        using var host = CreateHost(new AppPaths(directory), args);
        RecordStartup("HostCreated");
        BuildAvaloniaApp(host).StartWithClassicDesktopLifetime(args);
    }

    public static IHost CreateHost(IAppPaths paths, string[]? args = null)
    {
        var builder = Host.CreateApplicationBuilder(args ?? []);

        builder.Services.AddSingleton<IAppPaths>(paths);
        builder.Services.AddMailtreeData(paths.DatabaseFile);
        builder.Services.AddSingleton<DemoDataSeeder>();
        builder.Services.AddSingleton<ISecretStore>(_ => global::App.Platform.Security.NativeSecretStore.Create());
        builder.Services.AddSingleton<IAppClock, SystemAppClock>();
        builder.Services.AddSingleton<IPlatformCapabilityChecker, NativePlatformCapabilityChecker>();
        builder.Services.AddSingleton<IActiveAccountScope, ActiveAccountScope>();
        // Providers are created lazily for configured accounts.
        builder.Services.AddSingleton<IMailProviderFactory, MailProviderFactory>();
        builder.Services.AddSingleton<IMailProvider, AccountScopedMailProvider>();
        builder.Services.AddSingleton<global::App.Mail.Accounts.AccountService>();
        builder.Services.AddSingleton<global::App.Mail.Accounts.PublicSuffixDomains>();
        builder.Services.AddSingleton<global::App.Mail.Accounts.IDiscoveryTransport, global::App.Mail.Accounts.DiscoveryTransport>();
        builder.Services.AddSingleton<IAccountDiscovery, global::App.Mail.Accounts.AccountDiscovery>();
        builder.Services.AddSingleton<IGoogleMailAuthorization, global::App.Mail.Accounts.GoogleMailAuthorization>();
        builder.Services.AddSingleton<IAccountSetupService, global::App.Mail.Accounts.AccountSetupService>();
        builder.Services.AddSingleton<global::App.UI.Accounts.AccountSetupViewModel>();
        builder.Services.AddSingleton<global::App.UI.Accounts.AccountSetupView>();
        builder.Services.AddSingleton<SafeMessageRenderer>();
        builder.Services.AddSingleton<global::App.Core.Calendar.ICalendarDocumentCodec, global::App.Calendar.CalendarDocumentCodec>();
        builder.Services.AddSingleton<IReadMailService, ReadMailService>();
        builder.Services.AddSingleton<IMailActionService, MailActionService>();
        builder.Services.AddSingleton<IAttachmentService, AttachmentService>();
        builder.Services.AddSingleton<IAttachmentProtection>(_ => new global::App.Platform.Attachments.AttachmentProtectionWorker(
            Environment.ProcessPath ?? throw new InvalidOperationException(),
            Path.GetFileNameWithoutExtension(Environment.ProcessPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase) ? typeof(Program).Assembly.Location : null));
        builder.Services.AddSingleton<IAttachmentHandoff, global::App.Platform.Attachments.AttachmentHandoffService>();
        builder.Services.AddSingleton<IAttachmentTemporaryStore>(_ => new global::App.Platform.Attachments.AttachmentTemporaryStore(paths.ApplicationDataDirectory));
        builder.Services.AddSingleton<IImageThumbnailer, global::App.Imaging.ImageThumbnailer>();
        builder.Services.AddSingleton<global::App.UI.Attachments.AttachmentsViewModel>();
        builder.Services.AddSingleton<ReadMailViewModel>();
        builder.Services.AddSingleton<ISmimeService, WindowsSmimeService>();
        builder.Services.AddSingleton<IComposeService, ComposeService>();
        builder.Services.AddSingleton<IOutboxReviewService, OutboxReviewService>();
        builder.Services.AddTransient<ComposeViewModel>();
        builder.Services.AddTransient<ComposeView>(sp => new ComposeView { DataContext = sp.GetRequiredService<ComposeViewModel>(), Keymap = sp.GetRequiredService<KeymapRuntime>() });
        builder.Services.AddSingleton<Func<ComposeView>>(sp => () => sp.GetRequiredService<ComposeView>());
        builder.Services.AddSingleton<Func<AttachmentsPlaceholderView>>(sp => () => sp.GetRequiredService<AttachmentsPlaceholderView>());
        builder.Services.AddSingleton<Func<global::App.UI.Storage.StorageView>>(sp => () => sp.GetRequiredService<global::App.UI.Storage.StorageView>());
        builder.Services.AddSingleton<global::App.UI.Calendar.CalendarViewModel>();
        builder.Services.AddSingleton<global::App.UI.Calendar.CalendarView>();
        builder.Services.AddSingleton<Func<global::App.UI.Calendar.CalendarView>>(sp => () => sp.GetRequiredService<global::App.UI.Calendar.CalendarView>());
        builder.Services.AddSingleton<global::App.Core.Library.ILibraryExtractionWorker, global::App.Mail.Library.LibraryExtractionWorker>();
        builder.Services.AddSingleton<global::App.Core.Contacts.IAutomaticContactWorker, global::App.Mail.Contacts.AutomaticContactWorker>();
        builder.Services.AddSingleton<global::App.Core.Contacts.IContactDocumentCodec, global::App.Mail.Contacts.VCardDocumentCodec>();
        builder.Services.AddSingleton<global::App.UI.Contacts.ContactsViewModel>();
        builder.Services.AddSingleton<global::App.UI.Contacts.ContactsView>();
        builder.Services.AddSingleton<Func<global::App.UI.Contacts.ContactsView>>(sp => () => sp.GetRequiredService<global::App.UI.Contacts.ContactsView>());
        builder.Services.AddSingleton<ShellViewModel>();
        builder.Services.AddSingleton<MainWindow>();
        builder.Services.AddSingleton<MailPlaceholderView>();
        builder.Services.AddSingleton<AttachmentsPlaceholderView>();
        builder.Services.AddSingleton<DeferredDestinationView>();
        builder.Services.AddSingleton<global::App.UI.Storage.StorageView>();
        builder.Services.AddBusyBee(
            options => { options.Capacity = 256; options.OverflowStrategy = BusyBee.Queue.OverflowStrategy.Wait; },
            processor => processor.ParallelJobsCount = 4);
        builder.Services.AddSingleton<ISyncProgressStream, SyncProgressStream>();
        builder.Services.AddSingleton<IProviderErrorClassifier, ProviderErrorClassifier>();
        builder.Services.AddSingleton<RetryPolicy>();
        builder.Services.AddSingleton<DurableJobState>();
        builder.Services.AddScoped<ISyncJobHandler, DefaultSyncJobHandler>();
        builder.Services.AddSingleton<IJobQueue, BusyBeeJobQueue>();
        builder.Services.AddSingleton<global::App.Platform.Notifications.WindowsDesktopNotifications>();
        builder.Services.AddSingleton<global::App.Core.Calendar.ICalendarReminderNotifier, CalendarReminderNotifier>();
        builder.Services.AddSingleton<global::App.Core.Calendar.ICalendarReminderWorker, CalendarReminderWorker>();
        builder.Services.AddHostedService<CalendarNotificationLifetime>();
        builder.Services.AddHostedService<SyncScheduler>();
        builder.Services.AddHostedService<ImapPushScheduler>();
        builder.Services.AddSingleton<ILocalizationService>(ResourceLocalizationService.Shared);
        builder.Services.AddSingleton<CommandRegistry>(serviceProvider =>
        {
            var registry = new CommandRegistry();
            foreach (var command in new[] { ("account.discover", "AccountDiscover"), ("account.manual", "AccountManual"), ("account.test", "AccountTest"), ("account.save", "AccountSave"), ("account.cancel", "AccountCancel"), ("account.select", "AccountSelect") }) registry.Register(new(command.Item1, command.Item2, "account"));
            registry.Register(new("mail.link.open", "OpenExternalLink", "index"));
            registry.Register(new("mail.print", "PrintEmail", "index"));
            registry.Register(new("mail.code.copy", "LibraryCopy", "index"));
            registry.Register(new("mail.library", "LibraryOpen", "index"));
            registry.Register(new("mail.sender.copyname", "MailCopySenderName", "index"));
            registry.Register(new("mail.sender.copyaddress", "MailCopySenderAddress", "index"));
            registry.Register(new("mail.flag.toggle", "MailToggleStar", "index"));
            foreach (var action in Enum.GetNames<MailAction>()) registry.Register(new("mail.action." + action.ToLowerInvariant(), "MailAction" + action, "index"));
            registry.Register(new("account.policy", "AccountPolicySave", "account")); registry.Register(new("account.folderpolicy", "AccountFolderPolicySave", "account"));
            registry.Register(new("account.signin", "AccountSignIn", "account")); registry.Register(new("account.reconnect", "AccountReconnect", "account"));
            registry.Register(new("att.message.clear", "MailAllAttachments", "attachments"));
            registry.Register(new("mail.quickreply", "QuickReply", "index"));
            registry.Register(new("mail.quickreply.send", "ComposeSend", "index"));
            registry.Register(new("mail.quickreply.discard", "QuickReplyDiscard", "index"));
            registry.Register(new("mail.quickreply.undo", "QuickReplyUndo", "index"));
            registry.Register(new("mail.attachments", "MailViewAttachments", "index"));
            registry.Register(new("att.preview", "AttachmentPreview", "attachments"));
            registry.Register(new("att.layout.filters", "AttachmentResizeFilters", "attachments"));
            registry.Register(new("mail.filters.apply", "MailApplyFilters", "index"));
            foreach (var item in new[] { ("mailboxes", "MailResizeMailboxes"), ("headers", "MailResizeHeaders"), ("reset", "MailResetPanes") }) registry.Register(new("mail.layout." + item.Item1, item.Item2, "index"));
            registry.Register(new("mail.view.text", "MailTogglePlain", "index"));
            foreach (var action in new[] { "reply", "replyall", "forward" }) registry.Register(new("mail." + action, "Mail" + action, "index"));
            foreach (var action in new[] { ("refresh", "AttachmentApply"), ("view.list", "AttachmentList"), ("view.grid", "AttachmentGrid"), ("view.sender", "AttachmentBySender"), ("next", "AttachmentNextPage"), ("previous", "AttachmentPreviousPage"), ("save", "AttachmentSave"), ("open", "AttachmentOpen"), ("email", "AttachmentGoToEmail") }) registry.Register(new("att." + action.Item1, action.Item2, "attachments"));
            foreach (var command in new[] { ("library.tab.files", "LibraryFiles"), ("library.tab.links", "LibraryLinks"), ("library.tab.codes", "LibraryCodesBookings"), ("library.tab.receipts", "LibraryReceipts"), ("library.refresh", "LibraryApply"), ("library.next", "AttachmentNextPage"), ("library.previous", "AttachmentPreviousPage"), ("library.codes.all", "LibraryAll"), ("library.codes.verification", "LibraryVerification"), ("library.codes.shipping", "LibraryShipping"), ("library.codes.bookings", "LibraryBookings"), ("library.item.copy", "LibraryCopy"), ("library.item.open", "LibraryOpenProtected"), ("library.item.email", "LibraryGoToEmail"), ("library.item.review", "LibraryMarkReviewed"), ("library.item.dismiss", "LibraryDismiss"), ("library.code.reveal", "LibraryRevealCode"), ("library.sources.toggle", "LibraryShowSources"), ("library.receipts.export", "LibraryExportCsv"), ("library.receipt.save", "LibrarySaveReceipt") }) registry.Register(new(command.Item1, command.Item2, "attachments"));
            registry.Register(new CommandDefinition("help.show", "CommandHelp", "main"));
            registry.Register(new CommandDefinition("mail.search", "SearchMessages", "main"));
            registry.Register(new CommandDefinition("mail.next", "NextMessage", "reader"));
            registry.Register(new CommandDefinition("mail.previous", "PreviousMessage", "reader"));
            registry.Register(new CommandDefinition("mail.refresh", "RefreshMail", "main"));
            registry.Register(new CommandDefinition("nav.mail", "NavMail", "main"));
            foreach (var definition in new[] { ("calendar.reminders.pause", "CalendarRemindersPause"), ("calendar.reminders.enable", "CalendarRemindersEnable"), ("calendar.refresh", "LocalCalendarRefresh"), ("calendar.edit.cancel", "Cancel"), ("calendar.edit.discard", "ContactsDiscard"), ("calendar.edit.keep", "ContactsKeepEditing"), ("calendar.occurrence.edit", "CalendarEditOccurrence"), ("calendar.occurrence.cancel", "CalendarCancelOccurrence"), ("calendar.occurrence.confirm", "CalendarCancelOccurrence"), ("calendar.occurrence.keep", "Cancel"), ("calendar.import", "CalendarImport"), ("calendar.export", "CalendarExport"), ("calendar.previous", "LocalCalendarPrevious"), ("calendar.next", "LocalCalendarNext"), ("calendar.today", "LocalCalendarToday"), ("calendar.select", "LocalCalendarSelect"), ("calendar.new", "LocalCalendarNew"), ("calendar.edit", "LocalCalendarEdit"), ("calendar.save", "LocalWorkspaceSave"), ("calendar.delete", "LocalWorkspaceDelete"), ("calendar.delete.confirm", "LocalWorkspaceConfirmDelete"), ("calendar.delete.cancel", "Cancel") }) registry.Register(new(definition.Item1, definition.Item2, "calendar"));
            foreach (var definition in new[] { ("contacts.search", "Search"), ("contacts.activity.message", "ContactsRecentMessages"), ("contacts.activity.file", "ContactsRecentFiles"), ("contacts.activity.files", "ContactsRecentFiles"), ("contacts.capture.pause", "ContactsCapturePause"), ("contacts.capture.enable", "ContactsCaptureEnable"), ("contacts.capture.rules", "ContactsCaptureSaveRules"), ("contacts.edit", "ContactsEdit"), ("contacts.edit.cancel", "Cancel"), ("contacts.edit.discard", "ContactsDiscard"), ("contacts.edit.keep", "ContactsKeepEditing"), ("contacts.email.add", "ContactsAddEmail"), ("contacts.phone.add", "ContactsAddPhone"), ("contacts.email.remove", "ContactsRemoveEmail"), ("contacts.phone.remove", "ContactsRemovePhone"), ("contacts.email.send", "ContactsSendEmail"), ("contacts.email.copy", "ContactsCopyEmail"), ("contacts.phone.copy", "ContactsCopyPhone"), ("contacts.import", "ContactsImport"), ("contacts.export", "ContactsExport"), ("contacts.new", "LocalContactNew"), ("contacts.save", "LocalWorkspaceSave"), ("contacts.delete", "LocalWorkspaceDelete"), ("contacts.delete.confirm", "LocalWorkspaceConfirmDelete"), ("contacts.delete.cancel", "Cancel") }) registry.Register(new(definition.Item1, definition.Item2, "contacts"));
            registry.Register(new CommandDefinition("nav.calendar", "NavCalendar", "main"));
            registry.Register(new CommandDefinition("nav.contacts", "NavContacts", "main"));
            registry.Register(new CommandDefinition("nav.attachments", "NavAttachments", "main"));
            registry.Register(new CommandDefinition("nav.settings", "NavSettings", "main"));
            foreach (var command in new[] {
        new CommandDefinition("commands.show","CommandBar","main"), new CommandDefinition("compose.open","NewMessage","main"),
        new CommandDefinition("mail.back","BackToIndex","index"), new CommandDefinition("mail.more","LoadMore","index"),
        new CommandDefinition("mail.images.once","ShowImages","reader"), new CommandDefinition("mail.images.sender","AlwaysForSender","reader"),
        new CommandDefinition("theme.system","ThemeSystem","main"),new CommandDefinition("theme.light","ThemeLight","main"),new CommandDefinition("theme.dark","ThemeDark","main"),new CommandDefinition("theme.cycle","ThemeCycle","main"),new CommandDefinition("settings.theme","Appearance","settings"),new CommandDefinition("settings.language","InterfaceLanguage","settings"),new CommandDefinition("outbox.recover","RecoverOutgoingDraft","settings"),new CommandDefinition("storage.refresh","StorageRefresh","settings"),new CommandDefinition("storage.integrity","StorageIntegrity","settings"),new CommandDefinition("storage.vacuum","StorageVacuum","settings"),
        new CommandDefinition("compose.draft.save","SaveDraft","compose"),new CommandDefinition("compose.discard","DiscardDraft","compose"),new CommandDefinition("compose.drafts","OpenDrafts","main"),new CommandDefinition("compose.draft.open","OpenDraft","main"),
        new CommandDefinition("compose.send","ComposeSend","compose"), new CommandDefinition("compose.undo","ComposeUndo","compose") }) registry.Register(command);
            return registry;
        });
        builder.Services.AddSingleton<KeymapRuntime>(sp => new KeymapRuntime(sp.GetRequiredService<CommandRegistry>(), Path.Combine(paths.ApplicationDataDirectory, "keymap.json")));
        builder.Services.AddSingleton<IRedactedLogger, RedactedLogger>();
        builder.Logging.ClearProviders();
        builder.Services.AddSerilog((_, configuration) => configuration
            .MinimumLevel.Information()
            .WriteTo.Sink(new PrivacyLogSink(new LoggerConfiguration().WriteTo.File(
                Path.Combine(paths.LogDirectory, "waraka-.log"), rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7, shared: true).CreateLogger())));

        return builder.Build();
    }

    static AppBuilder BuildAvaloniaApp(IHost host) =>
        AppBuilder.Configure(() => new global::App.Desktop.App(host))
            .UsePlatformDetect()
    ;

}
