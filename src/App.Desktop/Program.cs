using App.Data;
using App.Data.Sqlite;
using App.Desktop.Logging;
using App.Platform.Paths;
using App.Sync;
using App.UI.Commands;
using App.UI.Localization;
using BusyBee;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

var paths = new AppPaths();
var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton<IAppPaths>(paths);
builder.Services.AddMailtreeData(paths.DatabaseFile);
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
await host.RunAsync();
