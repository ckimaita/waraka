# 04. Data model (SQLite sketch)

Migration 1 implements this schema in `App.Data.Migrations.InitialSchemaMigration`. It remains a starting point: refine it with real query plans and keep future migrations forward-only. Times are UTC instants (`*_utc`, integer Unix milliseconds) plus an IANA zone id where user-meaningful. IDs are `INTEGER PRIMARY KEY` locally; server ids are stored separately.

## Pragmas and file
`journal_mode=WAL`, `foreign_keys=ON`, `synchronous=NORMAL`, FTS5 required. One file holds everything (DECIDED). No file encryption (DECIDED).

## Core tables
```sql
CREATE TABLE schema_migrations(version INTEGER PRIMARY KEY, applied_utc INTEGER NOT NULL);

CREATE TABLE accounts(
  id INTEGER PRIMARY KEY, display_name TEXT NOT NULL, kind TEXT NOT NULL,   -- 'imap' | 'graph'
  email TEXT NOT NULL, config_json TEXT NOT NULL,                          -- hosts, ports, DAV urls; NO secrets
  secret_ref TEXT NOT NULL,                                                -- key into OS secret store
  sync_policy_json TEXT NOT NULL, created_utc INTEGER NOT NULL);

CREATE TABLE folders(
  id INTEGER PRIMARY KEY, account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
  server_path TEXT NOT NULL, role TEXT,                                    -- inbox/sent/drafts/archive/junk/trash/null
  uidvalidity INTEGER, uidnext INTEGER, highestmodseq INTEGER, delta_token TEXT,
  sync_mode TEXT NOT NULL DEFAULT 'window', window_days INTEGER DEFAULT 90,
  UNIQUE(account_id, server_path));

CREATE TABLE messages(
  id INTEGER PRIMARY KEY, folder_id INTEGER NOT NULL REFERENCES folders(id) ON DELETE CASCADE,
  server_uid INTEGER, server_id TEXT, message_id TEXT, in_reply_to TEXT, thread_key TEXT,
  subject TEXT, from_addr TEXT, from_name TEXT, date_utc INTEGER, size INTEGER,
  flags INTEGER NOT NULL DEFAULT 0, has_attachments INTEGER NOT NULL DEFAULT 0,
  body_state TEXT NOT NULL DEFAULT 'none',                                 -- none|partial|full
  snippet TEXT, smime_state TEXT, is_invite INTEGER NOT NULL DEFAULT 0);
CREATE INDEX ix_msg_folder_date ON messages(folder_id, date_utc DESC);
CREATE INDEX ix_msg_from ON messages(from_addr);

CREATE TABLE message_recipients(
  message_id INTEGER NOT NULL REFERENCES messages(id) ON DELETE CASCADE,
  kind TEXT NOT NULL, addr TEXT NOT NULL, name TEXT);                      -- to|cc|bcc

CREATE TABLE message_bodies(
  message_id INTEGER PRIMARY KEY REFERENCES messages(id) ON DELETE CASCADE,
  text_body TEXT, html_body TEXT, sanitized_html TEXT, raw_headers TEXT);

CREATE VIRTUAL TABLE messages_fts USING fts5(
  subject, from_text, body, attachment_names, content='', tokenize='unicode61 remove_diacritics 2');
```

## Attachments (first-class)
Metadata and bytes are separated so list queries never load blobs.
```sql
CREATE TABLE attachments(
  id INTEGER PRIMARY KEY, message_id INTEGER NOT NULL REFERENCES messages(id) ON DELETE CASCADE,
  part_id TEXT, filename TEXT NOT NULL, mime_type TEXT, type_group TEXT NOT NULL, -- pdf|word|excel|image|archive|other
  size INTEGER, content_hash TEXT, is_inline INTEGER NOT NULL DEFAULT 0,
  direction TEXT NOT NULL,                                                 -- received|sent
  sender_addr TEXT, received_utc INTEGER NOT NULL,                         -- denormalized for the Attachments view
  blob_state TEXT NOT NULL DEFAULT 'remote');                              -- remote|cached
CREATE INDEX ix_att_recv ON attachments(received_utc DESC);
CREATE INDEX ix_att_sender ON attachments(sender_addr, received_utc DESC);
CREATE INDEX ix_att_type ON attachments(type_group, received_utc DESC);
CREATE TABLE attachment_blobs(content_hash TEXT PRIMARY KEY, data BLOB NOT NULL, refcount INTEGER NOT NULL);
CREATE TABLE attachment_thumbs(content_hash TEXT PRIMARY KEY, mime TEXT, data BLOB NOT NULL, w INTEGER, h INTEGER);
```
Queries the views need: list/grid ordered by `received_utc`, filter by `type_group` set, `direction`, sender, date range, size; group by `sender_addr` with counts; join to `messages` for subject and "Go to email". Contact attachments: `sender_addr`/recipient in the contact's email set. Blob deduplication by `content_hash` (SHA-256); delete the blob when `refcount` hits zero. Use incremental blob I/O for large files and set a configurable per-file size ceiling.

## Calendar
```sql
CREATE TABLE calendars(id INTEGER PRIMARY KEY, account_id INTEGER REFERENCES accounts(id) ON DELETE CASCADE,
  name TEXT NOT NULL, color TEXT, server_id TEXT, sync_token TEXT, read_only INTEGER DEFAULT 0, is_local INTEGER DEFAULT 0);
CREATE TABLE events(id INTEGER PRIMARY KEY, calendar_id INTEGER NOT NULL REFERENCES calendars(id) ON DELETE CASCADE,
  uid TEXT NOT NULL, etag TEXT, ical_text TEXT NOT NULL,                   -- canonical source of truth
  summary TEXT, location TEXT, start_utc INTEGER, end_utc INTEGER, tzid TEXT, all_day INTEGER DEFAULT 0,
  rrule TEXT, organizer TEXT, my_status TEXT, UNIQUE(calendar_id, uid));
CREATE TABLE event_attendees(event_id INTEGER REFERENCES events(id) ON DELETE CASCADE, addr TEXT, name TEXT, status TEXT);
CREATE TABLE event_instances(event_id INTEGER, start_utc INTEGER, end_utc INTEGER);   -- expanded cache for visible ranges
```

## Contacts
```sql
CREATE TABLE contacts(id INTEGER PRIMARY KEY, book_id INTEGER, uid TEXT, etag TEXT, vcard_text TEXT,
  display_name TEXT, org TEXT, title TEXT, birthday TEXT, notes TEXT, photo_hash TEXT);
CREATE TABLE contact_emails(contact_id INTEGER REFERENCES contacts(id) ON DELETE CASCADE, addr TEXT, label TEXT);
CREATE INDEX ix_ce_addr ON contact_emails(addr);
CREATE TABLE contact_phones(contact_id INTEGER REFERENCES contacts(id) ON DELETE CASCADE, number TEXT, label TEXT);
CREATE TABLE contact_handles(contact_id INTEGER REFERENCES contacts(id) ON DELETE CASCADE,
  network TEXT NOT NULL, handle TEXT NOT NULL);                            -- instagram|facebook|tiktok|x|linkedin|custom:<name>
CREATE TABLE contact_channels(contact_id INTEGER REFERENCES contacts(id) ON DELETE CASCADE,
  channel TEXT NOT NULL, address TEXT, status TEXT);                       -- sms|whatsapp|telegram|signal; status: unknown|user_confirmed (detection DEFERRED)
```

## Operations
```sql
CREATE TABLE outbox(id INTEGER PRIMARY KEY, account_id INTEGER, raw_mime BLOB, send_after_utc INTEGER, attempts INTEGER DEFAULT 0, last_error TEXT, state TEXT);
CREATE TABLE pending_ops(id INTEGER PRIMARY KEY, account_id INTEGER, kind TEXT, target TEXT, payload_json TEXT, created_utc INTEGER, attempts INTEGER DEFAULT 0, state TEXT);
CREATE TABLE settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);
```

## Rules
- iCalendar and vCard text are stored verbatim (`ical_text`, `vcard_text`) so unknown properties survive round trips; parsed columns are a query index.
- Never store passwords, tokens or secret material in any table.
- Deleting an account cascades; blob refcounts are reconciled in the same transaction.
- Every migration has a test that upgrades from the previous schema using a populated sample file.
