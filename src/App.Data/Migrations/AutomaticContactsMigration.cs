using Microsoft.Data.Sqlite;

namespace App.Data.Migrations;

public sealed class AutomaticContactsMigration : ISchemaMigration
{
    public int Version => 7;
    public async Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = """
            ALTER TABLE contact_emails ADD COLUMN normalized_addr TEXT;
            CREATE INDEX ix_contact_email_normalized ON contact_emails(normalized_addr);
            ALTER TABLE contacts ADD COLUMN origins INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE contacts ADD COLUMN reviewed INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE messages ADD COLUMN contact_capture_facts TEXT;
            ALTER TABLE outbox ADD COLUMN submitted_utc INTEGER;
            CREATE TABLE contact_capture_settings(id INTEGER PRIMARY KEY CHECK(id=1),enabled INTEGER NOT NULL,enabled_since_utc INTEGER,generic_parts_json TEXT NOT NULL);
            INSERT INTO contact_capture_settings VALUES(1,1,NULL,'[]');
            CREATE TABLE contact_capture_suppressions(address TEXT PRIMARY KEY);
            CREATE TABLE contact_capture_jobs(id INTEGER PRIMARY KEY,account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,message_id INTEGER REFERENCES messages(id) ON DELETE CASCADE,outbox_id INTEGER REFERENCES outbox(id) ON DELETE CASCADE,source_key TEXT NOT NULL UNIQUE,kind TEXT NOT NULL,created_utc INTEGER NOT NULL,state TEXT NOT NULL DEFAULT 'pending');
            CREATE TABLE contact_capture_sources(contact_id INTEGER NOT NULL REFERENCES contacts(id) ON DELETE CASCADE,account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,origin INTEGER NOT NULL,PRIMARY KEY(contact_id,account_id,origin));
            CREATE TRIGGER remove_unreviewed_account_contacts BEFORE DELETE ON accounts BEGIN
              DELETE FROM contacts WHERE reviewed=0 AND origins<>0 AND (origins&19)=0
              AND id IN(SELECT contact_id FROM contact_capture_sources WHERE account_id=OLD.id)
              AND NOT EXISTS(SELECT 1 FROM contact_capture_sources s WHERE s.contact_id=contacts.id AND s.account_id<>OLD.id);
            END;
            CREATE INDEX ix_contact_capture_pending ON contact_capture_jobs(account_id,state,id);
            CREATE TRIGGER contact_capture_incoming_insert AFTER INSERT ON messages
            WHEN NEW.contact_capture_facts IS NOT NULL AND NEW.received_utc >= (SELECT enabled_since_utc FROM contact_capture_settings WHERE id=1 AND enabled=1)
            BEGIN
              INSERT OR IGNORE INTO contact_capture_jobs(account_id,message_id,source_key,kind,created_utc)
              SELECT account_id,NEW.id,'incoming:'||NEW.id,'incoming',NEW.received_utc FROM folders WHERE id=NEW.folder_id AND NEW.received_utc >= (SELECT created_utc FROM accounts WHERE accounts.id=folders.account_id) AND COALESCE(lower(role),'') NOT IN ('sent','drafts','junk','trash');
            END;
            CREATE TRIGGER contact_capture_incoming_update AFTER UPDATE OF contact_capture_facts ON messages
            WHEN NEW.contact_capture_facts IS NOT NULL AND NEW.received_utc >= (SELECT enabled_since_utc FROM contact_capture_settings WHERE id=1 AND enabled=1)
            BEGIN
              INSERT INTO contact_capture_jobs(account_id,message_id,source_key,kind,created_utc)
              SELECT account_id,NEW.id,'incoming:'||NEW.id,'incoming',NEW.received_utc FROM folders WHERE id=NEW.folder_id AND NEW.received_utc >= (SELECT created_utc FROM accounts WHERE accounts.id=folders.account_id) AND COALESCE(lower(role),'') NOT IN ('sent','drafts','junk','trash') ON CONFLICT(source_key) DO UPDATE SET state='pending' WHERE contact_capture_jobs.state='unknown' AND json_extract(NEW.contact_capture_facts,'$.Known')=1;
            END;
            CREATE TRIGGER contact_capture_submitted AFTER UPDATE OF state ON outbox
            WHEN NEW.state='sent' AND OLD.state<>'sent' AND NEW.submitted_utc >= (SELECT enabled_since_utc FROM contact_capture_settings WHERE id=1 AND enabled=1)
            BEGIN
              INSERT OR IGNORE INTO contact_capture_jobs(account_id,outbox_id,source_key,kind,created_utc) SELECT NEW.account_id,NEW.id,'outgoing:'||NEW.id,'outgoing',NEW.submitted_utc WHERE NEW.account_id IS NOT NULL;
            END;
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
        long? after = null;
        while (true)
        {
            var page = new List<(long Id, string Address)>();
            command.Parameters.Clear(); command.CommandText = "SELECT rowid,addr FROM contact_emails WHERE ($after IS NULL OR rowid>$after) ORDER BY rowid LIMIT 1000"; command.Parameters.AddWithValue("$after", (object?)after ?? DBNull.Value);
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken)) while (await reader.ReadAsync(cancellationToken)) page.Add((reader.GetInt64(0), reader.IsDBNull(1) ? "" : reader.GetString(1)));
            foreach (var item in page)
            {
                command.Parameters.Clear(); command.CommandText = "UPDATE contact_emails SET normalized_addr=$address WHERE rowid=$id"; command.Parameters.AddWithValue("$address", App.Core.Contacts.AutomaticContactPolicy.Normalize(item.Address)); command.Parameters.AddWithValue("$id", item.Id); await command.ExecuteNonQueryAsync(cancellationToken);
            }
            if (page.Count < 1000) break; after = page[^1].Id;
        }
    }
}
