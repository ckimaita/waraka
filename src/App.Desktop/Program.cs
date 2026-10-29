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
    [STAThread]
    public static void Main(string[] args)
    {
        using var host = CreateHost(new AppPaths(), args);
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
        builder.Services.AddSingleton<SafeMessageRenderer>();
        builder.Services.AddSingleton<IReadMailService, ReadMailService>();
        builder.Services.AddSingleton<ReadMailViewModel>();
        builder.Services.AddSingleton<IComposeService, ComposeService>();
        builder.Services.AddSingleton<IOutboxReviewService, OutboxReviewService>();
        builder.Services.AddTransient<ComposeViewModel>();
        builder.Services.AddTransient<ComposeView>(sp => new ComposeView { DataContext = sp.GetRequiredService<ComposeViewModel>(), Keymap = sp.GetRequiredService<KeymapRuntime>() });
        builder.Services.AddSingleton<Func<ComposeView>>(sp => () => sp.GetRequiredService<ComposeView>());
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
        builder.Services.AddHostedService<SyncScheduler>();
        builder.Services.AddSingleton<ILocalizationService>(ResourceLocalizationService.Shared);
        builder.Services.AddSingleton<CommandRegistry>(serviceProvider =>
        {
            var registry = new CommandRegistry();
            registry.Register(new CommandDefinition("help.show", "CommandHelp", "main"));
            registry.Register(new CommandDefinition("mail.search", "SearchMessages", "main"));
            registry.Register(new CommandDefinition("mail.next", "NextMessage", "reader"));
            registry.Register(new CommandDefinition("mail.previous", "PreviousMessage", "reader"));
            registry.Register(new CommandDefinition("mail.refresh", "RefreshMail", "main"));
            registry.Register(new CommandDefinition("nav.mail", "NavMail", "main"));
            registry.Register(new CommandDefinition("nav.calendar", "NavCalendar", "main"));
            registry.Register(new CommandDefinition("nav.contacts", "NavContacts", "main"));
            registry.Register(new CommandDefinition("nav.attachments", "NavAttachments", "main"));
            registry.Register(new CommandDefinition("nav.settings", "NavSettings", "main"));
            foreach (var command in new[] {
        new CommandDefinition("commands.show","CommandBar","main"), new CommandDefinition("compose.open","NewMessage","main"),
        new CommandDefinition("mail.back","BackToIndex","index"), new CommandDefinition("mail.more","LoadMore","index"),
        new CommandDefinition("mail.images.once","ShowImages","reader"), new CommandDefinition("mail.images.sender","AlwaysForSender","reader"),
        new CommandDefinition("settings.language","InterfaceLanguage","settings"),new CommandDefinition("outbox.recover","RecoverOutgoingDraft","settings"),new CommandDefinition("storage.refresh","StorageRefresh","settings"),new CommandDefinition("storage.integrity","StorageIntegrity","settings"),new CommandDefinition("storage.vacuum","StorageVacuum","settings"),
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
