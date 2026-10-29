using App.Core.Time;
using App.Data.Migrations;
using App.Data.Repositories;
using App.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace App.Data;

public static class DependencyInjection
{
	public static IServiceCollection AddMailtreeData(this IServiceCollection services, string databasePath)
	{
		services.AddSingleton(new SqliteConnectionFactory(databasePath));
		services.AddSingleton<IAppClock, SystemAppClock>();
		services.AddSingleton<ISchemaMigration, InitialSchemaMigration>();
		services.AddSingleton<SchemaMigrationRunner>();
		services.AddSingleton<SqliteDatabase>();
		services.AddSingleton<SqliteWriteQueue>();
		services.AddSingleton<AccountRepository>();
		services.AddSingleton<MessageRepository>();
		services.AddSingleton<MailFolderRepository>();
		services.AddSingleton<MailReadRepository>();
		services.AddSingleton<OutboxRepository>();
		services.AddSingleton<PendingOperationRepository>();
		services.AddSingleton<SyncStateRepository>();
		services.AddSingleton<AttachmentBlobRepository>();
		return services;
	}
}
