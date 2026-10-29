using Microsoft.Data.Sqlite;

namespace App.Data.Migrations;

/// <summary>Repairs the initial search index and establishes server identity/ownership.</summary>
public sealed class MailIntegrityMigration : ISchemaMigration
{
    public int Version => 2;

    public async Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            -- Preserve every pre-existing occurrence rather than deleting duplicate mail.
            UPDATE messages SET server_id = NULL
            WHERE server_id IS NOT NULL AND id NOT IN
              (SELECT MIN(id) FROM messages WHERE server_id IS NOT NULL GROUP BY folder_id, server_id);
            CREATE UNIQUE INDEX ux_message_server ON messages(folder_id, server_id);
            DROP TABLE messages_fts;
            CREATE VIRTUAL TABLE messages_fts USING fts5(subject, from_text, body, attachment_names,
              tokenize='unicode61 remove_diacritics 2');
            CREATE VIEW message_search_content AS
              SELECT m.id, COALESCE(m.subject,'') AS subject,
                COALESCE(m.from_name,'') || ' ' || COALESCE(m.from_addr,'') AS from_text,
                COALESCE(b.text_body,b.html_body,m.snippet,'') AS body,
                COALESCE((SELECT group_concat(filename,' ') FROM attachments WHERE message_id=m.id),'') AS attachment_names
              FROM messages m LEFT JOIN message_bodies b ON b.message_id=m.id;
            INSERT INTO messages_fts(rowid, subject, from_text, body, attachment_names)
              SELECT id, subject, from_text, body, attachment_names FROM message_search_content;
            CREATE TRIGGER message_search_insert AFTER INSERT ON messages BEGIN
              INSERT INTO messages_fts(rowid,subject,from_text,body,attachment_names)
                SELECT id,subject,from_text,body,attachment_names FROM message_search_content WHERE id=NEW.id;
            END;
            CREATE TRIGGER message_search_update AFTER UPDATE ON messages BEGIN
              DELETE FROM messages_fts WHERE rowid=NEW.id;
              INSERT INTO messages_fts(rowid,subject,from_text,body,attachment_names)
                SELECT id,subject,from_text,body,attachment_names FROM message_search_content WHERE id=NEW.id;
            END;
            CREATE TRIGGER message_search_delete AFTER DELETE ON messages BEGIN
              DELETE FROM messages_fts WHERE rowid=OLD.id;
            END;
            CREATE TRIGGER body_search_insert AFTER INSERT ON message_bodies BEGIN
              UPDATE messages SET body_state=body_state WHERE id=NEW.message_id;
            END;
            CREATE TRIGGER body_search_update AFTER UPDATE ON message_bodies BEGIN
              UPDATE messages SET body_state=body_state WHERE id=NEW.message_id;
            END;
            CREATE TRIGGER body_search_delete AFTER DELETE ON message_bodies BEGIN
              UPDATE messages SET body_state=body_state WHERE id=OLD.message_id;
            END;
            CREATE TRIGGER attachment_search_insert AFTER INSERT ON attachments BEGIN
              UPDATE messages SET has_attachments=1 WHERE id=NEW.message_id;
            END;
            CREATE TRIGGER attachment_search_update AFTER UPDATE ON attachments BEGIN
              UPDATE messages SET body_state=body_state WHERE id=NEW.message_id OR id=OLD.message_id;
            END;
            CREATE TRIGGER attachment_search_delete AFTER DELETE ON attachments BEGIN
              UPDATE messages SET has_attachments=EXISTS(SELECT 1 FROM attachments WHERE message_id=OLD.message_id) WHERE id=OLD.message_id;
              UPDATE attachment_blobs SET refcount=refcount-1 WHERE content_hash=OLD.content_hash;
              DELETE FROM attachment_blobs WHERE content_hash=OLD.content_hash AND refcount<=0;
              DELETE FROM attachment_thumbs WHERE content_hash=OLD.content_hash
                AND NOT EXISTS(SELECT 1 FROM attachment_blobs WHERE content_hash=OLD.content_hash);
            END;
            ALTER TABLE contacts ADD COLUMN account_id INTEGER REFERENCES accounts(id) ON DELETE CASCADE;
            CREATE TRIGGER account_work_delete AFTER DELETE ON accounts BEGIN
              DELETE FROM outbox WHERE account_id=OLD.id;
              DELETE FROM pending_ops WHERE account_id=OLD.id;
            END;
            CREATE TABLE drafts(id TEXT PRIMARY KEY,account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
              raw_mime BLOB NOT NULL,compose_json TEXT NOT NULL,server_id TEXT,revision INTEGER NOT NULL,state TEXT NOT NULL);
            CREATE TABLE job_failures(job_key TEXT PRIMARY KEY, account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
              attempts INTEGER NOT NULL, retry_at INTEGER NOT NULL, error_code TEXT NOT NULL);
            CREATE TABLE sender_content_permissions(sender TEXT PRIMARY KEY COLLATE NOCASE);
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
