using Microsoft.Data.Sqlite;

namespace App.Data.Sqlite;

public sealed class SqliteWriteQueue(SqliteConnectionFactory connectionFactory)
{
	private readonly SemaphoreSlim gate = new(1, 1);

	public async Task ExecuteAsync(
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

	public async Task<TResult> ExecuteAsync<TResult>(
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
