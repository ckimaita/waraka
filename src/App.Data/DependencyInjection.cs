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
        services.AddSingleton<ISchemaMigration, MailIntegrityMigration>();
        services.AddSingleton<ISchemaMigration, MailFeatureMigration>();
        services.AddSingleton<ISchemaMigration, MessageReceivedMigration>();
        services.AddSingleton<ISchemaMigration, ProviderLabelsMigration>();
        services.AddSingleton<ISchemaMigration, LocalWorkspaceMigration>();
        services.AddSingleton<ISchemaMigration, AutomaticContactsMigration>();
        services.AddSingleton<ISchemaMigration, ContactActivityMigration>();
        services.AddSingleton<ISchemaMigration, CalendarRemindersMigration>();
        services.AddSingleton<ISchemaMigration, LibraryExtractionMigration>();
        services.AddSingleton<ExtractionRepository>();
        services.AddSingleton<App.Core.Library.ILibraryService>(sp => sp.GetRequiredService<ExtractionRepository>());
        services.AddSingleton<CalendarReminderRepository>();
        services.AddSingleton<App.Core.Calendar.ICalendarReminderSettings>(sp => sp.GetRequiredService<CalendarReminderRepository>());
        services.AddSingleton<App.Core.Contacts.IContactActivityService, ContactActivityService>();
        services.AddSingleton<AutomaticContactRepository>();
        services.AddSingleton<App.Core.Contacts.IAutomaticContactSettings>(sp => sp.GetRequiredService<AutomaticContactRepository>());
        services.AddSingleton<App.Core.Contacts.ILocalContactStore, LocalContactStore>();
        services.AddSingleton<App.Core.Calendar.ILocalCalendarStore, LocalCalendarStore>();
        services.AddSingleton<SchemaMigrationRunner>();
        services.AddSingleton<SqliteDatabase>();
        services.AddSingleton<SqliteWriteQueue>();
        services.AddSingleton<AccountRepository>();
        services.AddSingleton<App.Core.Accounts.IAccountSyncStatusReader, AccountSyncStatusRepository>();
        services.AddSingleton<App.Core.Mail.IRecipientSuggestions, RecipientSuggestions>();
        services.AddSingleton<MessageRepository>();
        services.AddSingleton<MailFolderRepository>();
        services.AddSingleton<MailReadRepository>();
        services.AddSingleton<MessageIdentityRepository>();
        services.AddSingleton<App.Core.Mail.IRemoteContentPolicy, RemoteContentPolicy>();
        services.AddSingleton<OutboxRepository>();
        services.AddSingleton<DraftRepository>();
        services.AddSingleton<PendingOperationRepository>();
        services.AddSingleton<SyncStateRepository>();
        services.AddSingleton<AttachmentBlobRepository>();
        services.AddSingleton<AttachmentRepository>();
        services.AddSingleton<App.Core.Storage.IStorageMaintenance, StorageMaintenance>();
        services.AddSingleton<App.Core.Storage.IAppPreferences, AppPreferences>();
        return services;
    }
}
