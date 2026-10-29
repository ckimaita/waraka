using System.Diagnostics;
using Microsoft.Data.Sqlite;

var databasePath = Path.Combine(Path.GetTempPath(), $"mailtree-fts-{Guid.NewGuid():N}.db");
var connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString();

try
{
	await using var connection = new SqliteConnection(connectionString);
	await connection.OpenAsync();
	await using (var command = connection.CreateCommand())
	{
		command.CommandText = "PRAGMA journal_mode = WAL; CREATE TABLE messages(id INTEGER PRIMARY KEY, subject TEXT, body TEXT); CREATE VIRTUAL TABLE messages_fts USING fts5(subject, body);";
		await command.ExecuteNonQueryAsync();
	}

	await using (var transaction = connection.BeginTransaction())
	await using (var command = connection.CreateCommand())
	{
		command.Transaction = transaction;
		command.CommandText = "INSERT INTO messages(subject, body) VALUES ($subject, $body); INSERT INTO messages_fts(rowid, subject, body) VALUES (last_insert_rowid(), $subject, $body);";
		var subject = command.Parameters.Add("$subject", SqliteType.Text);
		var body = command.Parameters.Add("$body", SqliteType.Text);
		for (var i = 0; i < 100_000; i++)
		{
			subject.Value = $"Message {i} about project planning";
			body.Value = i % 10 == 0 ? "Quarterly project planning and synchronization review" : "Routine mail content with an attachment reference";
			await command.ExecuteNonQueryAsync();
		}
		await transaction.CommitAsync();
	}

	var timings = new List<double>();
	for (var i = 0; i < 25; i++)
	{
		await using var command = connection.CreateCommand();
		command.CommandText = "SELECT count(*) FROM messages_fts WHERE messages_fts MATCH $query;";
		command.Parameters.AddWithValue("$query", "planning");
		var stopwatch = Stopwatch.StartNew();
		_ = await command.ExecuteScalarAsync();
		stopwatch.Stop();
		if (i >= 5)
		{
			timings.Add(stopwatch.Elapsed.TotalMilliseconds);
		}
	}

	timings.Sort();
	Console.WriteLine($"Rows: 100000");
	Console.WriteLine($"Average search: {timings.Average():F2} ms");
	Console.WriteLine($"P95 search: {timings[(int)Math.Ceiling(timings.Count * 0.95) - 1]:F2} ms");
	await connection.CloseAsync();
	connection.Dispose();
}
finally
{
	if (File.Exists(databasePath))
	{
		File.Delete(databasePath);
		File.Delete(databasePath + "-shm");
		File.Delete(databasePath + "-wal");
	}
}
