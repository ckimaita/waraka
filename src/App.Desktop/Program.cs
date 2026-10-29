using App.Data;
using App.Data.Sqlite;
using App.Core.Mail;
using App.Core.Accounts;
using App.Core.Providers;
using App.Core.Security;
using App.Core.Time;
using App.Mail;
using App.Mail.Rendering;
using App.UI.Mail;
using App.Desktop.Logging;
using App.Platform.Paths;
using App.Sync;
using App.UI.Commands;
using App.UI.Localization;
using App.UI.Shell;
using Avalonia;
using BusyBee;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

var paths = new AppPaths();
var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton<IAppPaths>(paths);
builder.Services.AddMailtreeData(paths.DatabaseFile);
builder.Services.AddSingleton<ISecretStore>(sp =>
{
	var appPaths = sp.GetRequiredService<IAppPaths>();
	App.Platform.Security.IDataProtector protector = OperatingSystem.IsWindows()
		? new App.Platform.Security.DpapiDataProtector()
		: new App.Platform.Security.PortableDataProtector();
	return new App.Platform.Security.EncryptedFileSecretStore(appPaths, protector);
});
builder.Services.AddSingleton<IAppClock, SystemAppClock>();
builder.Services.AddSingleton<IActiveAccountScope, ActiveAccountScope>();
// Keep startup independent from account configuration. Replace this registration
// with the account-scoped MailKitImapProvider when an account is configured.
builder.Services.AddSingleton<IMailProviderFactory, MailProviderFactory>();
builder.Services.AddSingleton<IMailProvider, AccountScopedMailProvider>();
builder.Services.AddSingleton<App.Mail.Accounts.AccountService>();
builder.Services.AddSingleton<SafeMessageRenderer>();
builder.Services.AddSingleton<IReadMailService, ReadMailService>();
builder.Services.AddSingleton<ReadMailViewModel>();
builder.Services.AddSingleton<ShellViewModel>();
builder.Services.AddSingleton<MailPlaceholderView>();
builder.Services.AddSingleton<AttachmentsPlaceholderView>();
builder.Services.AddSingleton<DeferredDestinationView>();
builder.Services.AddBusyBee(
	options => options.Capacity = 256,
	processor => processor.ParallelJobsCount = 4);
builder.Services.AddSingleton<ISyncProgressStream, SyncProgressStream>();
builder.Services.AddSingleton<IProviderErrorClassifier, ProviderErrorClassifier>();
builder.Services.AddSingleton<RetryPolicy>();
builder.Services.AddScoped<ISyncJobHandler, DefaultSyncJobHandler>();
builder.Services.AddSingleton<IJobQueue, BusyBeeJobQueue>();
builder.Services.AddHostedService<SyncScheduler>();
builder.Services.AddSingleton<ILocalizationService, ResourceLocalizationService>();
builder.Services.AddSingleton<CommandRegistry>(serviceProvider =>
{
	var registry = new CommandRegistry();
	registry.Register(new CommandDefinition("help.show", "CommandHelp", "main"));
	registry.Register(new CommandDefinition("nav.mail", "NavMail", "main"));
	registry.Register(new CommandDefinition("nav.calendar", "NavCalendar", "main"));
	registry.Register(new CommandDefinition("nav.contacts", "NavContacts", "main"));
	registry.Register(new CommandDefinition("nav.attachments", "NavAttachments", "main"));
	registry.Register(new CommandDefinition("nav.settings", "NavSettings", "main"));
	return registry;
});
builder.Services.AddSingleton<IRedactedLogger, RedactedLogger>();
builder.Services.AddSerilog((_, configuration) => configuration
	.MinimumLevel.Information()
	.Enrich.FromLogContext()
	.WriteTo.File(
		Path.Combine(paths.LogDirectory, "waraka-.log"),
		rollingInterval: RollingInterval.Day,
		retainedFileCountLimit: 7,
		shared: true));

using var host = builder.Build();
await host.Services.GetRequiredService<SqliteDatabase>().InitializeAsync();
var logger = host.Services.GetRequiredService<IRedactedLogger>();
logger.Information("Waraka host initialized.");
BuildAvaloniaApp(host.Services).StartWithClassicDesktopLifetime(args);

static AppBuilder BuildAvaloniaApp(IServiceProvider services) =>
	AppBuilder.Configure(() => new App.Desktop.App(services))
		.UsePlatformDetect()
		.LogToTrace();
