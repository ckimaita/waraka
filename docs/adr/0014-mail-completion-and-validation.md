# ADR 0014: Mail completion work and validation evidence

- **Status:** Implementation defaults and measured evidence; remaining release gates open
- **Date:** 2026-10-30
- **Requirements:** MAIL-2/3/6, CON-4, KEY-1/5, STORE-1, S1/S2/S3/S6

## Implementation

Mail sorting and sender/date/attachment filters execute in SQLite before paging. Date filters explicitly use UTC ISO dates, with an inclusive through-date converted to an exclusive next-day bound. Date/sender/subject/size sort choices and unread-first ordering have deterministic ID tie breakers. Values are parameters; sort SQL comes only from a closed enum. Named command `mail.filters.apply` is available through the command bar. Search with a selected folder uses that folder; the service retains account-wide search for callers without a folder.

Compose attachments are copied asynchronously into draft-owned bytes. Draft JSON and raw MIME remain in SQLite, so reopening/sending never depends on the original source file. Initial limits are 20 attachments and 25 MiB combined; oversized/invalid filenames fail before outbox enqueue. Bytes currently appear in both draft JSON and MIME, a bounded storage/memory tradeoff to revisit before larger limits. Attach/remove are named commands. No attachment executes automatically.

Recipient suggestions query account-owned contacts and cached sender addresses, with a 20-result limit and stale-response guards. Orphaned historical contacts are excluded. Suggestions insert only on an explicit named command, for the most recently edited To/Cc/Bcc field. This is a local baseline, not a complete previously-seen-recipient index.

Signatures are account-scoped SQLite settings (not secrets), loaded into compose and explicitly inserted into the body. Save/insert are named commands; account deletion removes that signature. Existing drafts/replies are not modified automatically. The main window now enforces the owner's 1024×768 logical-pixel minimum.

## Native spikes

The Windows renderer probe flag was incorrectly in the shutdown handler. It now runs at startup. A Windows compatibility manifest prevents the native child-window host failure. Plain-only/forced-text paths avoid native initialization; failed navigation removes the native surface so cached text remains visible. Native observation confirms readable fallback and, after correcting host data-document permission and duplicate adapter-start navigation, successful synthetic HTML navigation. S1 real-newsletter/security corpus acceptance remains open.

The S3 Windows test imports a generated PKCS#12 into the current-user certificate store, signs through MimeKit WindowsSecureMimeContext, verifies cryptographic validity separately from untrusted-chain rejection, encrypts/decrypts, and removes only its generated certificate/key. No trusted root is installed. This establishes a viable Windows key-integration direction; production certificate import/management, trust UX, revocation policy and compose/read integration remain unimplemented. It does not select macOS/Linux key integration or permit storing PFX bundles in credential blobs.

## DAV and performance

The standalone DAV spike references the approved WebDAVClient 3.3.0 candidate without adding it to App.Dav. It uses candidate PROPFIND plus explicit protocol requests for CalDAV/CardDAV CRUD, preconditions and sync-token reports. Radicale 3.9.0 passes locally; Nextcloud 33.0.10 is pinned by image digest for Linux CI. Production discovery, raw-record persistence, provider/sync/UI integration and a second executed server result remain required before S2 acceptance.

The explicit performance fixture has 100,000 cached messages and 25,000 remote attachment metadata records. Native startup reporting is opt-in and requires the synthetic fixture marker; it closes its own measurement window. Results exclude external process-launch overhead, do not flush OS caches, and do not certify scrolling, live concurrent sync or attachment-byte-heavy operation. See [execution evidence](../remaining-work-execution-2026-10-30.md).
