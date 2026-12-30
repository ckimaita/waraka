# 04. Data model (SQLite sketch)

Migration 1 implements the starting schema in `App.Data.Migrations.InitialSchemaMigration`; this document is a sketch, not an exact migration listing. Refine it with real query plans and keep future migrations forward-only. Times are UTC instants (`*_utc`, integer Unix milliseconds) plus an IANA zone id where user-meaningful. IDs are `INTEGER PRIMARY KEY` locally; server ids are stored separately. Migration 2 (`MailIntegrityMigration`, ADR 0009) repairs indexing and identity, adds lifecycle triggers, owned contacts, durable drafts/retry state, and sender permissions. See the [audit follow-up](code-audit-2026-10-29.md) for evidence and remaining acceptance limits.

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
  subject TEXT, from_addr TEXT, from_name TEXT, date_utc INTEGER, received_utc INTEGER, size INTEGER,
  flags INTEGER NOT NULL DEFAULT 0, has_attachments INTEGER NOT NULL DEFAULT 0,
  body_state TEXT NOT NULL DEFAULT 'none',                                 -- none|partial|cached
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
  subject, from_text, body, attachment_names, tokenize='unicode61 remove_diacritics 2');
```

The declaration above reflects migration 2's contentful FTS5 index. Migration 1 incorrectly used `messages` as external content without matching columns. Migration 2 rebuilds indexed text through `message_search_content` and maintains it with message/body/attachment triggers. The writer no longer issues UPSERT against FTS virtual tables. A unique index on `(folder_id,server_id)` enforces server identity; existing duplicates retain their content with a null server ID rather than being deleted.

The migration also creates `sync_state` with account/collection uniqueness, cursors, IMAP state, etag, and update time. Sync execution uses persisted page checkpoints and job failure/backoff state. See the migration source for the complete SQL, including retry and sender-permission tables.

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
Queries the views need: list/grid ordered by `received_utc`, filter by `type_group` set, `direction`, sender, date range, size; group by `sender_addr` with counts; join to `messages` for subject and "Go to email". Contact attachments: `sender_addr`/recipient in the contact's email set. Blob deduplication by `content_hash` (SHA-256); delete the blob when `refcount` hits zero. AttachmentBlobRepository provides incremental blob I/O, verified hashes, and an injectable per-file size ceiling (100 MiB default).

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
CREATE TABLE contacts(id INTEGER PRIMARY KEY, account_id INTEGER REFERENCES accounts(id) ON DELETE CASCADE, book_id INTEGER, uid TEXT, etag TEXT, vcard_text TEXT,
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

## Durable draft and send lifecycle

Migration 2 adds `drafts(id,account_id,raw_mime,compose_json,server_id,revision,state)` with account deletion cascade. Draft MIME Message-Id identifies a persisted revision for server APPEND retries; acknowledging an older revision must not clear newer dirty edits. Discard is queued until server cleanup succeeds. Local compose data allows reopening while offline.

Outbox states include `pending`, `sending`, `sent`, `needs_review`, `recovering`, and `cancelled`. Claim/undo are conditional updates; a claim also checks send-after time. Startup converts interrupted sending/recovery to needs_review. Known pre-transmission failures may retry; uncertain delivery never automatically replays. Explicit recovery reserves a review item and creates a durable draft before cancelling the outgoing row.

## Rules
Migration 3 (`MailFeatureMigration`) converts previously untouched folder defaults (`window`, 90 days) to `inherit`; explicit non-default modes/windows remain intact. New folders use `inherit` until configured. Account policy JSON now includes `mirrorMode`; older JSON defaults to `window`. It also adds indexes on attachment message/part and pending-operation account/state. `MailFeatureMigrationTests` verifies a populated v2 upgrade and backup. No credentials or OAuth grants are added to the schema.

Attachment `part_id` values produced by current IMAP indexing use `mime:<part-specifier>`. `content_hash`/`blob_state` distinguish remote metadata from cached content. Attachment MIME/size metadata is advisory; download and preview enforce their own bounds. `attachment_thumbs` caches normalized PNG raster previews keyed by blob hash. `message_bodies.raw_headers` currently stores serialized reply-recipient context, rather than a verbatim full header block. App settings also store the selected account ID under `account.active`.

- iCalendar and vCard text are stored verbatim (`ical_text`, `vcard_text`) so unknown properties survive round trips; parsed columns are a query index.
- Never store passwords, tokens or secret material in any table.
- Account/message deletion cascades declared owned data and uses triggers for queued work and attachment blob references. Contacts now have nullable account ownership. Historical contacts without reconstructable ownership are preserved; new account-owned contacts must set account_id.
- Every migration has a test that upgrades from the previous schema using a populated sample file.

## Protected mail and reply metadata follow-up (ADR 0015)

The existing `messages.smime_state` now stores the enum name of the verification/decryption snapshot at download. No certificate bundles, private keys or import passwords enter SQLite. Draft compose JSON adds optional S/MIME flags/public certificate fingerprint, bounded reply References/In-Reply-To and an undo-send delay (legacy documents default to five seconds). No schema migration is needed for these existing columns/JSON extensions. Protected internal attachment identities use `smime:<index>` and are retrieved by bounded whole-message fetch/decryption; ordinary MIME section retrieval is unchanged. Cached-body reads restore indexed attachment metadata instead of dropping it.

Encrypted drafts use `local_only` while awaiting usable personal-certificate encryption, then `protected_dirty` and `protected_clean` after upload acknowledgement. Only dirty/protected_dirty/deleting rows enter server sync. Account/revision checks prevent stale encryption completion from replacing newer edits. These are values of the existing TEXT state column, requiring no migration. Local compose JSON remains readable; server MIME bodies and attachments are encrypted to self. Reply-context JSON includes optional `WasEncrypted` so offline replies and forwards inherit protection. Recovery draft creation and outgoing cancellation share one transaction; an existing edited recovery draft is preserved.

Presentation preference (ADR 0016): the existing settings table stores `ui.theme` as `system`, `light` or `dark`. Missing/unrecognized values follow the OS appearance. This is non-secret app configuration and requires no schema migration.


UI completeness (2026-10-31): incoming header display names now populate the existing messages.from_name column. Attachment query DTOs optionally carry SenderDisplayName, SenderGroupKey and SenderMatchCount; no new columns/migration are needed. Grouped queries compute per-sender counts over the account/filter-scoped result before pagination; the key uses SQLite lower/coalesce consistently with that partition, and UI groups by the returned key. Counts are omitted for ordinary list/grid queries. These correctness additions are not PERF-1/S14 index tuning. Existing zero received timestamps represent unavailable dates in presentation; no synthetic epoch date is shown.

## Message receipt time (migration 4)

`messages.received_utc` is nullable Unix milliseconds from IMAP `INTERNALDATE`, separate from sender-supplied `date_utc`. The provider requests the summary field and sync persists it on header upsert; missing metadata on a later response does not erase a known value. Existing rows migrate without fabricated backfill and acquire receipt time when their headers are next refreshed. IMAP imports/appends can preserve a chosen INTERNALDATE, so this is server metadata, not a verified delivery audit trail. Folder/filter/FTS/account-owned message lookups project both dates and the stored sender name. Date sorting and date filters use `COALESCE(received_utc,date_utc)` to match the timestamp shown in the list, with deterministic ID tie-breaking. Full production-query timing/index tuning for this expression remains PERF-1 / S14; this UI correction does not claim new large-store acceptance. No index is added for this display-only field. Upgrade tests preserve existing mail, FTS and policy state; normal migration backup/transaction protections apply.

Attachment header indexing now sets `messages.has_attachments` when non-inline parts exist, including cached-message repair on the next header/index refresh. The message-scoped attachment query constrains message ID together with the owning account. No new index or schema change beyond migration 4 is introduced by the reader follow-up.

## Provider labels and mail delta checkpoints (migration 5 / ADR 0021)

Migration 5 adds nullable `messages.provider_labels_json`. NULL is unknown/unavailable; an empty JSON array is known supported and empty. Bounded values are preserved through all account-scoped message projections; no folder relationship or count is inferred from labels. Populated upgrade/reopen tests retain prior mail. Normal backup and migration transactions apply.

Mail `sync_state.etag` stores a versioned mirror-policy fingerprint, distinct from DAV resource ETags. UIDVALIDITY/UIDNEXT/HIGHESTMODSEQ form a completed baseline only after data/body processing succeeds. Incomplete cursor state, changed policy, reset or rollback triggers full reconciliation. Pending local mutations remain authoritative while replay is outstanding. No credentials or raw provider exceptions are added to storage.

## Local workspace implementation — 2026-11-01

[ADR 0024](adr/0024-local-calendar-and-contact-workspaces.md): schema 6 marks intentionally local contacts without adopting historical unowned rows. Core-backed local contact CRUD/search and compose suggestions, and local Calendar persistence plus bounded appointment/agenda editor are implemented. Windows host navigation enables the actual local pages; Ctrl+Alt+C/ Ctrl+Alt+A and named commands provide keyboard access. Calendar grid/exception UI, reminders, ICS/vCard import/export and the required Library extraction remain incomplete. Launch-language additions need human review. Use the [finite Windows release checklist](windows-v1-release-checklist.md), not superseded broad acceptance campaigns.

## Calendar grid / Contacts transfer continuation — 2026-11-01

[ADR 0025](adr/0025-calendar-grids-and-local-vcard-transfer.md) and [execution evidence](calendar-contacts-execution-2026-11-01.md) record culture-aligned day-cell grids/navigation and bounded local vCard import/export. Existing UID/raw columns now round-trip, without a migration or new dependency. Native picker/locale acceptance remains; exception editing, reminders, ICS and #72 remain incomplete. Pushed baseline 721392d has successful Windows CI; subsequent local work is not covered by that remote run.

## Contacts-first batch and ATT-9

[ADR 0026](adr/0026-contacts-first-editing-and-attachment-scope.md) and [execution evidence](contacts-first-execution-2026-11-01.md) record the local card/editor workflow, per-address compose/copy, dirty-edit/close guards, search/limit feedback, and global role-scoped attachment exclusions with explicit message access preserved. No migration/dependency is added. Contacts activity remains next; Calendar follows Contacts and #72 remains required. These changes are local, with publication/native review still open.


## Automatic useful-contact capture — 2026-11-01

[ADR 0027](adr/0027-automatic-useful-contact-capture.md) records CON-6/#75 implementation: incoming selected-header classification, acknowledged outgoing To/Cc, bounded durable jobs, provenance/review and origin filters, persistent removal suppression, pause/enable and configurable exact generic-address rules. Schema 7 preserves historical origins as unknown, avoids historical backfill, and records source ownership. This supersedes earlier unimplemented/Ready statements for #74. Signature parsing #75 remains Backlog. Previously local f1d4d31/9582b49 and scope commit 711a100 are now published on master.

Validation: full audited restore, Release build, whitespace gate, **362 passed / one Linux-only skip**, and Gitleaks history/worktree scans passed. Controlled transport, migration and headless checks use fixtures; native Contacts workflow/accessibility and human translations remain open. Next: contact-linked recent mail/files and focused Contacts review, then Calendar and required Library #72. No completion of those later steps is claimed.


## Contact-linked activity and focused review — 2026-11-01

[ADR 0028](adr/0028-contact-linked-local-activity.md): Contacts now shows selected-account recent messages and Files side by side with exact multi-address sender/To/Cc matching, source-message navigation and View all files. Schema 8 indexes senders/recipients and bounded existing cached metadata without fetching mail or creating contacts. Files retain ATT-9 exclusions; selection/account guards reject stale results. Local Windows light/dark and keyboard review found unclear empty panels, now corrected. Native clipboard/pickers and screen-reader acceptance remain open; Contacts #40 is not blanket release-accepted.

Full quality gate: audited restore, Release build, whitespace, **366 tests passed / one Linux-only skip**, Gitleaks history/worktree scans. This supersedes earlier contact-activity-unimplemented statements/counts. Approved steps 1–3 are implemented/published, step 4 has focused review evidence and explicit remaining native checks; Calendar workflows (step 5) and required Library #72 (step 6) remain implementation work. No signature parsing is added.


## Calendar transfer, recurrence and edit safety — 2026-11-01

[ADR 0029](adr/0029-local-calendar-transfer-and-occurrence-editing.md): bounded transactional ICS transfer, preserving event updates, single-occurrence edit/cancel with stable original identity, overlapping moved instances, repeat presets and explicit New/Edit/read-only states are implemented. Unsaved edits survive selection/re-entry and close asks before discard; pending work is awaited. Viewer/event zones are independent. Keyboard defaults: Ctrl+N, F2, Ctrl+S, Ctrl+Shift+I/E. The isolated native review verified navigation/editor layout and led to quieter today styling, toolbar spacing, empty-day feedback and editor focus improvements.

Full quality gate: **374 passed / one Linux-only skip**, audited restore/Release build, whitespace and Gitleaks history/worktree checks. This supersedes earlier claims that ICS/exception UI are wholly absent. Step 5 remains in progress: persisted desktop reminders, remaining Calendar polish and native picker/accessibility acceptance are not complete. Step 6 / Library #72 remains required and unimplemented. Owner selected skipping encrypted messages during extraction, masked codes, a 10-minute likely-expired heuristic and optional clipboard clearing off by default; remaining S20 design/corpus work is still open.


## Persisted Calendar reminder implementation — 2026-11-01

[ADR 0030](adr/0030-persisted-local-calendar-reminders.md) records schema 9, provider-free bounded BusyBee scanning with a persisted cursor, source-fingerprint checks, deduplicated claims/retries/crash uncertainty, Calendar reminder controls/status and generic Windows notification requests. Supported single DISPLAY pre-start minute/hour alarms round-trip in the editor; other imported actions/formats remain inert. No package was added. This supersedes earlier reminder-unimplemented statements, but does not close native visible-delivery/OS-policy acceptance or remaining Calendar visual work.

Full quality gate: **384 passed / one Linux-only skip**, audited restore/Release build, whitespace and Gitleaks history/worktree scans. Existing retry rows survive upgrade and global local jobs need no mail account. Steps 1–3 are published and step 4 has focused review evidence; step 5 has the Calendar transfer/exception/reminder implementation with stated acceptance gaps. Step 6 / Library #72 is next and remains unimplemented pending the S20 spike. Owner Library defaults/quality/retention decisions are recorded in the canonical product spec.


## S15 bounded-input evidence — 2026-11-01

[ADR 0031](adr/0031-bounded-local-calendar-input-subset.md) and the [controlled spike report](spikes/s15-local-calendar-input-2026-11-01.md) define the accepted explicit-file Calendar subset before Library booking integration: linear lexical limits, basic daily/weekly/monthly/yearly recurrence, known Tzdb/Windows zone IDs and unambiguous single-instance exceptions. Unsupported combinatorial rules, VTIMEZONE blocks and malformed/ambiguous resources are refused without modifying the source. Full quality gate: **400 passed / one Linux-only skip**, audited restore/build, whitespace and Gitleaks scans. S15/#18 stays partial: hard containment/native hostile-input acceptance remains in the essential release floor. This is not general calendar interoperability certification.


## S20 Library design snapshot — 2026-11-02

[ADR 0032](adr/0032-item-first-library-extraction-and-reconciliation.md) and the [S20 report](spikes/s20-library-extraction-2026-11-02.md) record the selected bounded design, owner privacy/retention/quality choices and a reusable 39-case synthetic harness. Field-aware synthetic precision/recall is 100% for these fixtures; this is not representative-mail accuracy. Determinism, resource limits, no URL fetching, decimal storage and correction/dismissal retention experiments pass. Full gate: **401 passed / one Linux-only skip**, restore audit/build/whitespace/Gitleaks. Production extraction storage, background jobs and Library tabs remain next; no LIB-1–5 completion is claimed.


## Library extraction (schema version 10)

Migration 10 adds `messages.library_revision/library_origin`, bounded body hash/eligibility/structured-data/culture metadata, extractor-version and per-message run tables, typed extraction occurrences with source ranges and nullable base payloads, grouped per-account `library_states` and source anchors, plus optional Library-created Calendar links. Header/body/attachment changes invalidate work using a revision guard. Eviction clears extracted base payloads; retained correction/dismissal state is anchored to live source messages and cascades on final source/account deletion. Money is serialized as invariant decimal strings and calculated in C# decimal arithmetic. The repository enforces account ownership on each query/commit. See ADR 0032.
