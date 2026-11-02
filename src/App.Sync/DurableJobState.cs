using App.Data.Sqlite;

namespace App.Sync;

public sealed class DurableJobState(SqliteWriteQueue writes, SqliteConnectionFactory connections)
{
    public async Task<(int Attempts, long RetryAt)> ReadAsync(string key, CancellationToken token)
    {
        await using var connection = await connections.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT attempts,retry_at FROM job_failures WHERE job_key=$key";
        command.Parameters.AddWithValue("$key", key);
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? (reader.GetInt32(0), reader.GetInt64(1)) : (0, 0);
    }
    public Task FailAsync(SyncJob job, int attempts, long retryAt, string code, CancellationToken token) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "INSERT INTO job_failures(job_key,account_id,attempts,retry_at,error_code) SELECT $key,$account,$attempts,$at,$code WHERE $account IS NULL OR EXISTS(SELECT 1 FROM accounts WHERE id=$account) ON CONFLICT(job_key) DO UPDATE SET attempts=$attempts,retry_at=$at,error_code=$code";
        command.Parameters.AddWithValue("$key", job.Key); command.Parameters.AddWithValue("$account", job.Kind == SyncJobKind.LocalCalendarReminders ? DBNull.Value : job.AccountId);
        command.Parameters.AddWithValue("$attempts", attempts); command.Parameters.AddWithValue("$at", retryAt); command.Parameters.AddWithValue("$code", code);
        await command.ExecuteNonQueryAsync(ct);
    }, token);
    public Task ResetAccountAsync(long accountId, CancellationToken token = default) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "DELETE FROM job_failures WHERE account_id=$account"; command.Parameters.AddWithValue("$account", accountId); await command.ExecuteNonQueryAsync(ct);
    }, token);
    public Task CompleteAsync(string key, CancellationToken token) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "DELETE FROM job_failures WHERE job_key=$key"; command.Parameters.AddWithValue("$key", key);
        await command.ExecuteNonQueryAsync(ct);
    }, token);
}
