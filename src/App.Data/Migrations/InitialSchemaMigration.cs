using Microsoft.Data.Sqlite;

namespace App.Data.Migrations;

public sealed class InitialSchemaMigration : ISchemaMigration
{
    public int Version => 1;

    public async Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
			CREATE TABLE accounts(
			  id INTEGER PRIMARY KEY,
			  display_name TEXT NOT NULL,
			  kind TEXT NOT NULL,
			  email TEXT NOT NULL,
			  config_json TEXT NOT NULL,
			  secret_ref TEXT NOT NULL,
			  sync_policy_json TEXT NOT NULL,
			  created_utc INTEGER NOT NULL);

			CREATE TABLE folders(
			  id INTEGER PRIMARY KEY,
			  account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
			  server_path TEXT NOT NULL,
			  role TEXT,
			  uidvalidity INTEGER,
			  uidnext INTEGER,
			  highestmodseq INTEGER,
			  delta_token TEXT,
			  sync_mode TEXT NOT NULL DEFAULT 'window',
			  window_days INTEGER NOT NULL DEFAULT 90,
			  UNIQUE(account_id, server_path));

			CREATE TABLE messages(
			  id INTEGER PRIMARY KEY,
			  folder_id INTEGER NOT NULL REFERENCES folders(id) ON DELETE CASCADE,
			  server_uid INTEGER,
			  server_id TEXT,
			  message_id TEXT,
			  in_reply_to TEXT,
			  thread_key TEXT,
			  subject TEXT,
			  from_addr TEXT,
			  from_name TEXT,
			  date_utc INTEGER,
			  size INTEGER,
			  flags INTEGER NOT NULL DEFAULT 0,
			  has_attachments INTEGER NOT NULL DEFAULT 0,
			  body_state TEXT NOT NULL DEFAULT 'none',
			  snippet TEXT,
			  smime_state TEXT,
			  is_invite INTEGER NOT NULL DEFAULT 0);
			CREATE INDEX ix_msg_folder_date ON messages(folder_id, date_utc DESC);
			CREATE INDEX ix_msg_from ON messages(from_addr);

			CREATE TABLE message_recipients(
			  message_id INTEGER NOT NULL REFERENCES messages(id) ON DELETE CASCADE,
			  kind TEXT NOT NULL,
			  addr TEXT NOT NULL,
			  name TEXT);

			CREATE TABLE message_bodies(
			  message_id INTEGER PRIMARY KEY REFERENCES messages(id) ON DELETE CASCADE,
			  text_body TEXT,
			  html_body TEXT,
			  sanitized_html TEXT,
			  raw_headers TEXT);

			CREATE VIRTUAL TABLE messages_fts USING fts5(
			  subject,
			  from_text,
			  body,
			  attachment_names,
			  content='messages',
			  content_rowid='id',
			  tokenize='unicode61 remove_diacritics 2');

			CREATE TABLE attachments(
			  id INTEGER PRIMARY KEY,
			  message_id INTEGER NOT NULL REFERENCES messages(id) ON DELETE CASCADE,
			  part_id TEXT,
			  filename TEXT NOT NULL,
			  mime_type TEXT,
			  type_group TEXT NOT NULL,
			  size INTEGER,
			  content_hash TEXT,
			  is_inline INTEGER NOT NULL DEFAULT 0,
			  direction TEXT NOT NULL,
			  sender_addr TEXT,
			  received_utc INTEGER NOT NULL,
			  blob_state TEXT NOT NULL DEFAULT 'remote');
			CREATE INDEX ix_att_recv ON attachments(received_utc DESC);
			CREATE INDEX ix_att_sender ON attachments(sender_addr, received_utc DESC);
			CREATE INDEX ix_att_type ON attachments(type_group, received_utc DESC);

			CREATE TABLE attachment_blobs(
			  content_hash TEXT PRIMARY KEY,
			  data BLOB NOT NULL,
			  refcount INTEGER NOT NULL);
			CREATE TABLE attachment_thumbs(
			  content_hash TEXT PRIMARY KEY,
			  mime TEXT,
			  data BLOB NOT NULL,
			  w INTEGER,
			  h INTEGER);

			CREATE TABLE sync_state(
			  id INTEGER PRIMARY KEY,
			  account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
			  collection_key TEXT NOT NULL,
			  cursor TEXT,
			  uidvalidity INTEGER,
			  uidnext INTEGER,
			  highestmodseq INTEGER,
			  etag TEXT,
			  updated_utc INTEGER NOT NULL,
			  UNIQUE(account_id, collection_key));

			CREATE TABLE calendars(
			  id INTEGER PRIMARY KEY,
			  account_id INTEGER REFERENCES accounts(id) ON DELETE CASCADE,
			  name TEXT NOT NULL,
			  color TEXT,
			  server_id TEXT,
			  sync_token TEXT,
			  read_only INTEGER NOT NULL DEFAULT 0,
			  is_local INTEGER NOT NULL DEFAULT 0);
			CREATE TABLE events(
			  id INTEGER PRIMARY KEY,
			  calendar_id INTEGER NOT NULL REFERENCES calendars(id) ON DELETE CASCADE,
			  uid TEXT NOT NULL,
			  etag TEXT,
			  ical_text TEXT NOT NULL,
			  summary TEXT,
			  location TEXT,
			  start_utc INTEGER,
			  end_utc INTEGER,
			  tzid TEXT,
			  all_day INTEGER NOT NULL DEFAULT 0,
			  rrule TEXT,
			  organizer TEXT,
			  my_status TEXT,
			  UNIQUE(calendar_id, uid));
			CREATE TABLE event_attendees(
			  event_id INTEGER REFERENCES events(id) ON DELETE CASCADE,
			  addr TEXT,
			  name TEXT,
			  status TEXT);
			CREATE TABLE event_instances(
			  event_id INTEGER,
			  start_utc INTEGER,
			  end_utc INTEGER);

			CREATE TABLE contacts(
			  id INTEGER PRIMARY KEY,
			  book_id INTEGER,
			  uid TEXT,
			  etag TEXT,
			  vcard_text TEXT,
			  display_name TEXT,
			  org TEXT,
			  title TEXT,
			  birthday TEXT,
			  notes TEXT,
			  photo_hash TEXT);
			CREATE TABLE contact_emails(
			  contact_id INTEGER REFERENCES contacts(id) ON DELETE CASCADE,
			  addr TEXT,
			  label TEXT);
			CREATE INDEX ix_ce_addr ON contact_emails(addr);
			CREATE TABLE contact_phones(
			  contact_id INTEGER REFERENCES contacts(id) ON DELETE CASCADE,
			  number TEXT,
			  label TEXT);
			CREATE TABLE contact_handles(
			  contact_id INTEGER REFERENCES contacts(id) ON DELETE CASCADE,
			  network TEXT NOT NULL,
			  handle TEXT NOT NULL);
			CREATE TABLE contact_channels(
			  contact_id INTEGER REFERENCES contacts(id) ON DELETE CASCADE,
			  channel TEXT NOT NULL,
			  address TEXT,
			  status TEXT);

			CREATE TABLE outbox(
			  id INTEGER PRIMARY KEY,
			  account_id INTEGER,
			  raw_mime BLOB,
			  send_after_utc INTEGER,
			  attempts INTEGER NOT NULL DEFAULT 0,
			  last_error TEXT,
			  state TEXT NOT NULL);
			CREATE TABLE pending_ops(
			  id INTEGER PRIMARY KEY,
			  account_id INTEGER,
			  kind TEXT NOT NULL,
			  target TEXT NOT NULL,
			  payload_json TEXT NOT NULL,
			  created_utc INTEGER NOT NULL,
			  attempts INTEGER NOT NULL DEFAULT 0,
			  state TEXT NOT NULL);
			CREATE TABLE settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);
			""";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
