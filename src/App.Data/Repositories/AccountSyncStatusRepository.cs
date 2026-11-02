using App.Core.Accounts;
using App.Core.Providers;
using App.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class AccountSyncStatusRepository(SqliteConnectionFactory connections) : IAccountSyncStatusReader
{
    public async Task<ProviderErrorKind?> GetOutstandingErrorAsync(long accountId, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken); await using var command = connection.CreateCommand();
        // Prioritize outstanding non-retryable failures; never read exception text or mailbox fields.
        command.CommandText = "SELECT error_code FROM job_failures WHERE account_id=$account ORDER BY retry_at DESC,job_key LIMIT 1";
        command.Parameters.AddWithValue("$account", accountId);
        var code = await command.ExecuteScalarAsync(cancellationToken) as string;
        return code is null ? null : Enum.TryParse<ProviderErrorKind>(code, out var kind) && Enum.IsDefined(kind) ? kind : ProviderErrorKind.Unknown;
    }
}
