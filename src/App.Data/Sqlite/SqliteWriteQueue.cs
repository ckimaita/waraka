using Microsoft.Data.Sqlite;

namespace App.Data.Sqlite;

public sealed class SqliteWriteQueue(SqliteConnectionFactory connectionFactory)
{
    public Task ExecuteAsync(Func<SqliteConnection, SqliteTransaction, CancellationToken, Task> operation, CancellationToken cancellationToken = default) =>
        Task.Run(() => ExecuteCoreAsync(operation, cancellationToken), cancellationToken);
    public Task<TResult> ExecuteAsync<TResult>(Func<SqliteConnection, SqliteTransaction, CancellationToken, Task<TResult>> operation, CancellationToken cancellationToken = default) =>
        Task.Run(() => ExecuteCoreAsync(operation, cancellationToken), cancellationToken);
    public Task<T> ExecuteExclusiveAsync<T>(Func<SqliteConnection, CancellationToken, Task<T>> operation, CancellationToken token = default) => Task.Run(async () =>
    {
        await gate.WaitAsync(token);
        try { await using var connection = await connectionFactory.OpenAsync(token); return await operation(connection, token); }
        finally { gate.Release(); }
    }, token);
    private readonly SemaphoreSlim gate = new(1, 1);

    private async Task ExecuteCoreAsync(
        Func<SqliteConnection, SqliteTransaction, CancellationToken, Task> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        await gate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await connectionFactory.OpenAsync(cancellationToken);
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await operation(connection, transaction, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<TResult> ExecuteCoreAsync<TResult>(
        Func<SqliteConnection, SqliteTransaction, CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        await gate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await connectionFactory.OpenAsync(cancellationToken);
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            var result = await operation(connection, transaction, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        finally
        {
            gate.Release();
        }
    }
}
