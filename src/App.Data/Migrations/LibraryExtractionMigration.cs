using Microsoft.Data.Sqlite;
using App.Data.Library;
using App.Core.Security;
namespace App.Data.Migrations;

public sealed class LibraryExtractionMigration : ISchemaMigration
{
    public int Version => 10;
    public async Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand(); cmd.Transaction = transaction; cmd.CommandText = """
          ALTER TABLE messages ADD COLUMN library_revision INTEGER NOT NULL DEFAULT 0;
          ALTER TABLE messages ADD COLUMN library_origin TEXT;
          ALTER TABLE message_bodies ADD COLUMN library_hash TEXT;
          ALTER TABLE message_bodies ADD COLUMN library_eligible INTEGER NOT NULL DEFAULT 0;
          ALTER TABLE message_bodies ADD COLUMN library_data TEXT;
          ALTER TABLE message_bodies ADD COLUMN library_culture TEXT;
          ALTER TABLE message_bodies ADD COLUMN library_data_status TEXT NOT NULL DEFAULT 'unknown';
          CREATE TABLE extraction_versions(id TEXT PRIMARY KEY,version INTEGER NOT NULL);
          CREATE TABLE extraction_runs(message_id INTEGER NOT NULL REFERENCES messages(id) ON DELETE CASCADE,extractor TEXT NOT NULL REFERENCES extraction_versions(id),version INTEGER NOT NULL,body_hash TEXT NOT NULL,revision INTEGER NOT NULL,status TEXT NOT NULL,notices TEXT NOT NULL,PRIMARY KEY(message_id,extractor));
          CREATE TABLE extractions(id INTEGER PRIMARY KEY,message_id INTEGER NOT NULL REFERENCES messages(id) ON DELETE CASCADE,extractor TEXT NOT NULL REFERENCES extraction_versions(id),stable_key TEXT NOT NULL,kind INTEGER NOT NULL,group_key TEXT NOT NULL,base_payload TEXT,confidence REAL NOT NULL,source_range TEXT NOT NULL,source_kind INTEGER NOT NULL,source_revision TEXT NOT NULL,stale INTEGER NOT NULL DEFAULT 0,UNIQUE(message_id,extractor,stable_key));
          CREATE INDEX ix_extraction_kind_source ON extractions(kind,message_id);
          CREATE INDEX ix_extraction_group ON extractions(kind,group_key);
          CREATE TABLE library_states(account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,kind INTEGER NOT NULL,group_key TEXT NOT NULL,overrides TEXT,dismissed INTEGER NOT NULL DEFAULT 0,reviewed INTEGER NOT NULL DEFAULT 0,reviewed_revision TEXT,PRIMARY KEY(account_id,kind,group_key));
          CREATE TABLE library_state_sources(account_id INTEGER NOT NULL,kind INTEGER NOT NULL,group_key TEXT NOT NULL,message_id INTEGER NOT NULL REFERENCES messages(id) ON DELETE CASCADE,PRIMARY KEY(account_id,kind,group_key,message_id),FOREIGN KEY(account_id,kind,group_key) REFERENCES library_states(account_id,kind,group_key) ON DELETE CASCADE);
          CREATE INDEX ix_library_state_source ON library_state_sources(message_id);
          CREATE TRIGGER library_state_cleanup AFTER DELETE ON library_state_sources BEGIN DELETE FROM library_states WHERE account_id=OLD.account_id AND kind=OLD.kind AND group_key=OLD.group_key AND NOT EXISTS(SELECT 1 FROM library_state_sources s WHERE s.account_id=OLD.account_id AND s.kind=OLD.kind AND s.group_key=OLD.group_key);END;
          CREATE TABLE library_calendar_links(id INTEGER PRIMARY KEY,account_id INTEGER REFERENCES accounts(id) ON DELETE SET NULL,source_message_id INTEGER REFERENCES messages(id) ON DELETE SET NULL,group_key TEXT NOT NULL,calendar_id INTEGER NOT NULL REFERENCES calendars(id) ON DELETE CASCADE,event_id INTEGER NOT NULL REFERENCES events(id) ON DELETE CASCADE,UNIQUE(account_id,group_key,calendar_id));
          CREATE TRIGGER library_header_revision AFTER UPDATE OF subject,from_addr,from_name,date_utc,received_utc,contact_capture_facts,smime_state ON messages WHEN OLD.subject IS NOT NEW.subject OR OLD.from_addr IS NOT NEW.from_addr OR OLD.from_name IS NOT NEW.from_name OR OLD.date_utc IS NOT NEW.date_utc OR OLD.received_utc IS NOT NEW.received_utc OR OLD.contact_capture_facts IS NOT NEW.contact_capture_facts OR OLD.smime_state IS NOT NEW.smime_state BEGIN UPDATE messages SET library_revision=library_revision+1 WHERE id=NEW.id;END;
          CREATE TRIGGER library_attachment_revision AFTER INSERT ON attachments BEGIN UPDATE messages SET library_revision=library_revision+1 WHERE id=NEW.message_id;END;
          CREATE TRIGGER library_attachment_cached AFTER UPDATE OF content_hash ON attachments WHEN OLD.content_hash IS NOT NEW.content_hash BEGIN UPDATE messages SET library_revision=library_revision+1 WHERE id=NEW.message_id;END;
          CREATE TRIGGER library_body_evicted AFTER DELETE ON message_bodies BEGIN
            UPDATE extractions SET base_payload=NULL,stale=1 WHERE message_id=OLD.message_id;
            DELETE FROM extractions WHERE message_id=OLD.message_id AND NOT EXISTS(SELECT 1 FROM library_states s JOIN messages m ON m.id=extractions.message_id JOIN folders f ON f.id=m.folder_id WHERE s.account_id=f.account_id AND s.kind=extractions.kind AND s.group_key=extractions.group_key);
            DELETE FROM extraction_runs WHERE message_id=OLD.message_id;
          END;
          CREATE TRIGGER library_body_inserted AFTER INSERT ON message_bodies BEGIN UPDATE messages SET library_revision=library_revision+1 WHERE id=NEW.message_id;END;
          CREATE TRIGGER library_body_changed AFTER UPDATE OF library_hash,library_eligible,library_culture ON message_bodies WHEN OLD.library_hash IS NOT NEW.library_hash OR OLD.library_culture IS NOT NEW.library_culture OR NEW.library_eligible=0 BEGIN
            UPDATE messages SET library_revision=library_revision+1 WHERE id=NEW.message_id;
            UPDATE extractions SET base_payload=NULL,stale=1 WHERE message_id=NEW.message_id;
            DELETE FROM extractions WHERE message_id=NEW.message_id AND NOT EXISTS(SELECT 1 FROM library_states s JOIN messages m ON m.id=extractions.message_id JOIN folders f ON f.id=m.folder_id WHERE s.account_id=f.account_id AND s.kind=extractions.kind AND s.group_key=extractions.group_key);
            DELETE FROM extraction_runs WHERE message_id=NEW.message_id;
          END;
          """; await cmd.ExecuteNonQueryAsync(cancellationToken);
        long after = 0;
        while (true)
        {
            cmd.Parameters.Clear(); cmd.CommandText = "SELECT b.message_id,substr(b.text_body,1,1048577),substr(b.html_body,1,1048577),substr(b.raw_headers,1,65537),m.smime_state FROM message_bodies b JOIN messages m ON m.id=b.message_id WHERE b.message_id>$after ORDER BY b.message_id LIMIT 25"; cmd.Parameters.AddWithValue("$after", after); var rows = new List<(long Id, string? Text, string? Html, string? Headers, string Smime)>();
            await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken)) while (await reader.ReadAsync(cancellationToken)) rows.Add((reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.IsDBNull(4) ? "None" : reader.GetString(4)));
            if (rows.Count == 0) break;
            foreach (var row in rows) { var classified = LibraryBodyPolicy.Classify(row.Text, row.Html, null, row.Headers, Enum.TryParse<SmimeState>(row.Smime, out var state) ? state : SmimeState.Unavailable); cmd.Parameters.Clear(); cmd.CommandText = "UPDATE message_bodies SET library_hash=$hash,library_eligible=$eligible,library_data_status=$status WHERE message_id=$id"; cmd.Parameters.AddWithValue("$id", row.Id); cmd.Parameters.AddWithValue("$hash", (object?)classified.Hash ?? DBNull.Value); cmd.Parameters.AddWithValue("$eligible", classified.Eligible ? 1 : 0); cmd.Parameters.AddWithValue("$status", classified.Status); await cmd.ExecuteNonQueryAsync(cancellationToken); }
            after = rows[^1].Id;
        }
    }
}
