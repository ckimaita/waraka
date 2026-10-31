using App.Core.Accounts;
using App.Core.Providers;
using App.Core.Security;
using App.Core.Time;
using App.Data.Migrations;
using App.Data.Repositories;
using App.Data.Sqlite;
using App.Mail;
using App.Mail.Accounts;
using App.Mail.Imap;
using Xunit;

namespace App.IntegrationTests;

public sealed class MailProviderFactoryTests : IDisposable
{
    private readonly string testDir;
    private readonly SqliteDatabase database;
    private readonly AccountRepository accountRepository;
    private readonly InMemorySecretStore secretStore;
    private readonly MailProviderFactory factory;
    private readonly AccountService accountService;

    public MailProviderFactoryTests()
    {
        testDir = Path.Combine(Path.GetTempPath(), "mailtree_prov_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDir);
        var dbPath = Path.Combine(testDir, "test.db");

        var connectionFactory = new SqliteConnectionFactory(dbPath);
        var clock = new SystemAppClock();
        var writeQueue = new SqliteWriteQueue(connectionFactory);
        var migrationRunner = new SchemaMigrationRunner(clock, [new InitialSchemaMigration(), new MailIntegrityMigration()]);
        database = new SqliteDatabase(connectionFactory, migrationRunner);
        database.InitializeAsync().GetAwaiter().GetResult();

        accountRepository = new AccountRepository(writeQueue, connectionFactory, clock);
        secretStore = new InMemorySecretStore();
        factory = new MailProviderFactory(accountRepository, secretStore);
        accountService = new AccountService(accountRepository, secretStore);
    }

    public void Dispose()
    {
        if (Directory.Exists(testDir))
        {
            try { Directory.Delete(testDir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public async Task GetDefaultProviderAsync_ReturnsUnavailableProvider_WhenNoAccounts()
    {
        var provider = await factory.GetDefaultProviderAsync();

        Assert.IsType<UnavailableMailProvider>(provider);
        var folders = await provider.ListFoldersAsync();
        Assert.Empty(folders);
    }

    [Fact]
    public async Task DemoAccountsNeverBecomeDefaultNetworkProviders()
    {
        await accountRepository.AddAsync("Demo", "demo", "demo@waraka.local", "{}", "demo-ref", "{}");
        Assert.IsType<UnavailableMailProvider>(await factory.GetDefaultProviderAsync());
    }

    [Fact]
    public async Task GetDefaultProviderAsyncReturnsOwnedProviderWhenAccountConfigured()
    {
        var config = new ImapAccountConfig("imap.example.com", 993, true, "user@example.com");
        var accountId = await accountService.AddImapAccountAsync("Test Account", "user@example.com", config, "test_token_abc");

        var provider = await factory.GetDefaultProviderAsync();

        await using var lifetime = Assert.IsAssignableFrom<IAsyncDisposable>(provider);
    }

    [Fact]
    public async Task AccountConnectionSlotsAreBoundedCancellableAndReleasedExactlyOnce()
    {
        var config = new ImapAccountConfig("imap.example.test", 993, true, "fixture@example.test");
        var account = await accountService.AddImapAccountAsync("Fixture", "fixture@example.test", config, "fixture-secret");
        var other = await accountService.AddImapAccountAsync("Other", "other@example.test", config, "other-fixture-secret");
        var held = new List<IAsyncDisposable>();
        try
        {
            for (var i = 0; i < 4; i++) held.Add((IAsyncDisposable)await factory.CreateForAccountAsync(account));
            using var stop = new CancellationTokenSource();
            var blocked = factory.CreateForAccountAsync(account, stop.Token);
            Assert.False(blocked.IsCompleted); stop.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => blocked);
            await using var independent = (IAsyncDisposable)await factory.CreateForAccountAsync(other).WaitAsync(TimeSpan.FromSeconds(2));
            await held[0].DisposeAsync(); await held[0].DisposeAsync();
            await using var replacement = (IAsyncDisposable)await factory.CreateForAccountAsync(account).WaitAsync(TimeSpan.FromSeconds(2));
            using var secondStop = new CancellationTokenSource();
            var stillBounded = factory.CreateForAccountAsync(account, secondStop.Token);
            Assert.False(stillBounded.IsCompleted); secondStop.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stillBounded);
        }
        finally { foreach (var provider in held) await provider.DisposeAsync(); }
    }
    [Fact]
    public async Task AccountScopedMailProvider_DelegatesToUnavailable_WhenNoAccounts()
    {
        var scopedProvider = new AccountScopedMailProvider(factory);

        var folders = await scopedProvider.ListFoldersAsync();

        Assert.Empty(folders);
    }

    [Fact]
    public async Task AccountService_RemoveAccount_DeletesSecretAndRecord()
    {
        var config = new ImapAccountConfig("imap.example.com", 993, true, "user@example.com");
        var accountId = await accountService.AddImapAccountAsync("To Delete", "user@example.com", config, "token_to_remove");

        var account = await accountService.GetAccountAsync(accountId);
        Assert.NotNull(account);
        var secret = await secretStore.GetAsync(account.SecretReference);
        Assert.Equal("token_to_remove", secret);

        var removed = await accountService.RemoveAccountAsync(accountId);
        Assert.True(removed);

        var accountAfter = await accountService.GetAccountAsync(accountId);
        Assert.Null(accountAfter);
        var secretAfter = await secretStore.GetAsync(account.SecretReference);
        Assert.Null(secretAfter);
    }
}
