using Microsoft.Data.Sqlite;
namespace App.Data.Migrations;

public sealed class CalendarRemindersMigration : ISchemaMigration
{
    public int Version => 9;
    public async Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand(); cmd.Transaction = transaction; cmd.CommandText = "ALTER TABLE job_failures RENAME TO legacy_job_failures; CREATE TABLE job_failures(job_key TEXT PRIMARY KEY,account_id INTEGER REFERENCES accounts(id) ON DELETE CASCADE,attempts INTEGER NOT NULL,retry_at INTEGER NOT NULL,error_code TEXT NOT NULL); INSERT INTO job_failures SELECT * FROM legacy_job_failures; DROP TABLE legacy_job_failures; CREATE TABLE calendar_reminders(id INTEGER PRIMARY KEY,event_id INTEGER NOT NULL REFERENCES events(id) ON DELETE CASCADE,occurrence_key TEXT NOT NULL,due_utc INTEGER NOT NULL,doc_hash TEXT NOT NULL,state TEXT NOT NULL DEFAULT 'pending',attempts INTEGER NOT NULL DEFAULT 0,retry_utc INTEGER NOT NULL DEFAULT 0,lease_until_utc INTEGER NOT NULL DEFAULT 0,UNIQUE(event_id,occurrence_key)); CREATE INDEX ix_calendar_reminder_due ON calendar_reminders(state,due_utc);"; await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}
