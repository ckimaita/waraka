# 01. Product spec

## 1. Summary
Product identity: **Waraka**, by **Byte 10 / Byte10.com**, bundle identifier `com.byte10.waraka` (ADR 0008). Mailtree is the historical project/solution name.
A desktop email client for Windows, macOS and Linux that unifies **mail, calendar, contacts and attachments** in one fast, keyboard-driven app. Data is cached locally in a single SQLite file and synced with the user's own servers. Differentiator: **attachments are a first-class view** (the file is primary, the email it came in is secondary), and the app is operable entirely from the keyboard in an Alpine-inspired way.

## 2. Principles
1. Keyboard first, mouse friendly.
2. Local first: everything is readable and searchable offline within the configured sync window.
3. Private by default: no telemetry, remote content blocked, credentials in the OS secret store.
4. Standards over lock-in: IMAP/SMTP, CalDAV/CardDAV, iCalendar, vCard, S/MIME.
5. Honest UI: if a capability is unavailable for an account (for example attendee free/busy), say "Unknown" instead of guessing.

## 3. Scope
**In v1 (DECIDED):** desktop only (Windows 11 x64 first release; macOS and Linux follow later, ADR 0012); IMAP/SMTP with OAuth2; Microsoft Exchange/365 via Microsoft Graph; CalDAV + CardDAV; sanitized HTML mail in a webview; S/MIME sign/encrypt; local SQLite file; multilingual UI; Alpine-inspired configurable keymap.

**Deferred (DECIDED):** mobile (Android/iOS) and touch layouts; messaging channels (SMS, WhatsApp, Telegram, Signal) beyond storing handles; PGP; Google Calendar/People APIs; encryption of the SQLite file.

**Non-goals:** a web version, a server component, built-in AI features, telemetry.

## 4. Requirements
Each ID is referenced by tests and PRs. "Status" follows the legend in `AGENTS.md`.

### 4.1 Accounts and sync (ACC)
- ACC-1: Add accounts: generic IMAP/SMTP (password or OAuth2), Gmail and Outlook-style OAuth2 over IMAP/SMTP, Microsoft 365/Exchange via Graph. Multiple accounts at once.
- ACC-2: CalDAV and CardDAV can be configured per account (auto-discovery via `.well-known` and SRV where possible, manual URL fallback).
- ACC-3: Per account and per folder, the user sets how much to mirror: **headers only**, **window** (default last 90 days), or **full**. Default: window. (DEFAULT)
- ACC-4: Sync is incremental and resumable; the UI shows per-account sync state and the last error in plain language.
- ACC-5: Removing an account removes its local data after confirmation.
- ACC-6: **Email-address-based automatic setup (DECIDED).** Entering an email address and choosing automatic setup discovers mail settings using Thunderbird-compatible provider autoconfig XML and the Thunderbird ISP database (ISPDB), following the discovery policy in [ADR 0010](adr/0010-mail-account-autoconfiguration.md). Populate editable IMAP/SMTP hosts, ports, TLS modes, authentication options, and username templates; substitute address placeholders locally. Prefer provider-hosted settings, use ISPDB as a fallback, and support MX-provider discovery when direct-domain discovery fails. Show the configuration source and proposed servers before authentication. Discovery is asynchronous/cancellable; no match, offline operation, unsupported configuration, or failed validation leads to an actionable manual setup path. ISPDB receives only the domain, never the full address, password, or tokens. No plaintext HTTP discovery or silent TLS downgrade. Existing Graph-only M365 routing remains authoritative; autoconfig does not add POP3 or legacy Exchange protocols. Reference: [Thunderbird autoconfig / ISPDB](https://github.com/thunderbird/autoconfig).

ACC-6 acceptance: deterministic HTTP/DNS fixtures cover provider precedence, direct and MX-derived ISPDB results, local placeholder substitution, TLS/authentication choices, manual overrides, unsupported providers, invalid/hostile XML, timeouts, cancellation, offline/no-match states, and absence of address/credential disclosure in discovery requests/logs. Headless tests cover the localized keyboard-only setup/review/manual-fallback flow; account creation requires explicit acceptance and a connection/authentication check, not merely a discovery hit.

### 4.2 Mail (MAIL)
- MAIL-1: Folder list with unread counts; labels shown where the server supports them. See mock "Mail".
- MAIL-2: Message index: sort by date/sender/subject/size, unread-first option, multi-select, bulk actions. Threaded view: DEFERRED unless trivial.
- MAIL-3: Search over headers, body and attachment filenames using SQLite FTS5, with filters (sender, date, folder, has-attachment). Target: under 200 ms for 100k messages (DEFAULT target).
- MAIL-4: Reading pane renders sanitized HTML in a webview, with a plain-text alternative toggle. Remote content blocked; "Load once" and "Always for this sender" controls. Links open in the system browser after showing the real URL.
- MAIL-5: Actions: reply, reply all, forward, archive, delete, move, flag, mark read/unread, junk.
- MAIL-6: Compose opens in its own window (mock "Compose"): From, To/Cc/Bcc with contact autocomplete, Subject, body, attachments, signature, draft autosave to the server Drafts folder.
- MAIL-7: Sending goes through a persistent **outbox** with retry and a short **undo-send** window (DEFAULT 5 s, configurable). Messages are never lost if the app quits mid-send.
- MAIL-8: Compose editor: **DECIDED**, plain text with optional HTML (ADR 0005/0008). Rich editing is not required for v1; mock formatting controls do not expand that scope.
- MAIL-9: **S/MIME**: verify signatures on read and show trust state; sign and encrypt on compose; minimal certificate management UI. V1 supports imported personal software certificates (`.p12`/`.pfx`); smartcards and hardware tokens are deferred beyond v1 (owner decision, ADR 0012). Certificate and private-key storage/integration per OS remains **OPEN** (spike S3).

### 4.3 Meeting invites (INV)
- INV-1: Messages with `text/calendar` (iTIP REQUEST/CANCEL/REPLY) show an invite card (mock "Meeting invite") with when, where, who, and **Accept / Tentative / Decline**.
- INV-2: Responding sends an iTIP REPLY by email (or via the provider where required) and updates the local calendar.
- INV-3: Conflict detection against the user's own calendars, shown as a clear warning.
- INV-4: An availability panel shows the user's day with the invite as a proposed block. Attendee free/busy is shown **only when the account can supply it** (Graph `getSchedule`, CalDAV free-busy REPORT); otherwise show "Unknown". Suggested "everyone free" times only appear when data is available.
- INV-5: "Propose new time": v1 opens a reply with the suggested time in the body. Protocol counter-proposals are DEFERRED.

### 4.4 Calendar (CAL)
- CAL-1: Day, week, month views; multiple calendars with colors; mini month navigator (mock "Calendar").
- CAL-2: Create, edit, delete events with recurrence (RRULE), exceptions, reminders (VALARM) delivered as desktop notifications, attendees, location and notes.
- CAL-3: Time zones are explicit: events keep their own IANA zone; the UI shows the viewer zone and, when different, the event zone.
- CAL-4: Sync via CalDAV and Graph. Local-only calendars are allowed. Import/export `.ics`.

### 4.5 Contacts (CON)
- CON-1: Alphabetical list with search and detail pane (mock "Contacts").
- CON-2: Fields: names, multiple emails and phones, organization/title, birthday, notes, photo, **social handles** (Instagram, Facebook, TikTok, X, LinkedIn, plus custom type and handle or URL), **messaging channel fields** (SMS, WhatsApp, Telegram, Signal: stored and displayed; detection and in-app messaging DEFERRED).
- CON-3: Contact detail has **Recent messages** and **Attachments** sections side by side. Attachments follow the file-first pattern (ATT-1) and a "View all N" button opens the Attachments view filtered to this contact.
- CON-4: Compose autocomplete uses contacts and previously seen addresses.
- CON-5: Sync via CardDAV and Graph. Import/export `.vcf`.

### 4.6 Attachments view (ATT)
- ATT-1: **The file is the primary item; the email it arrived in is secondary.** Each row/card leads with a type badge or thumbnail, the filename, size and type; the sender, subject and date are secondary text. Every item has **Open email** / **Go to email**.
- ATT-2: Three views (mocks "Attachments: list / grid / by sender"): **List**, **Grid** (thumbnail cards), **Group by sender** (sender header with avatar, name, file count).
- ATT-3: Filters in the left pane: all files, received, sent, **file type** (PDF, Word, Excel, Images, Archives, Other; multi-select checkboxes), sender, date received, size. Sort: newest first (default), name, size, type.
- ATT-4: Search over filename in v1. Content search (text extracted from documents): DEFERRED.
- ATT-5: Preview pane: PNG/JPEG image preview for the first Windows release; other formats use explicit Save/Open (embedded PDF preview deferred beyond the first Windows release; PDFs use explicit safe external opening initially, ADR 0012), **Open**, **Save as**, and a "Received in" block with subject, sender, date and **Go to email**.
- ATT-6: One row per attachment occurrence (DEFAULT). Storage is deduplicated by content hash; the UI does not merge duplicates in v1.
- ATT-7: Safety: attachments open from a temporary copy; executables and scripts show a warning first; no auto-execution; sanitize filenames on save.
- ATT-8: Thumbnails are generated in the background (Magick.NET) and cached in the database.

### 4.7 Keyboard navigation (KEY)
- KEY-1: Every screen is fully operable by keyboard; the first-run and help screens list the keys.
- KEY-2: Default keymap is **Alpine-inspired** (single-key commands, context-sensitive, `?` for help); see `docs/05-ux-and-keyboard.md`. Not a clone.
- KEY-3: Keymaps are data (a JSON file) and user-editable; conflicts are reported. (DECIDED: configurable)
- KEY-4: Text inputs keep normal OS editing shortcuts (copy, paste, select all).
- KEY-5: A command bar lists every command by name (DEFAULT shortcut `Ctrl+K`).

### 4.8 Multilingual (I18N)
- I18N-1: UI language selectable at runtime without restart; defaults to the OS language.
- I18N-2: Source language en-US; adding a language must require no code change.
- I18N-3: Plurals, number/date/time formatting and sorting follow the selected culture. Right-to-left layouts mirror correctly (FlowDirection).
- I18N-4: Test with a pseudo-locale, one RTL language and one CJK language in CI screenshots/tests.
- I18N-5: Mail content is never translated; only app chrome.

### 4.9 Local store (STORE)
- STORE-1: One SQLite file holds metadata, message bodies, attachment bytes, calendar, contacts and settings (DECIDED). Location per OS app-data conventions; path configurable.
- STORE-2: No encryption of the file (DECIDED). Credentials and tokens go to the OS secret store only.
- STORE-3: Versioned forward-only migrations; the app refuses to open a newer schema than it knows.
- STORE-4: Keep local copies after server deletion: **DECIDED**, off by default; per-account configuration comes later (Q6, ADR 0008).
- STORE-5: Integrity and size tools: vacuum, integrity check, and a storage usage view per account.

## 5. Non-functional requirements (DEFAULT targets, adjust with evidence)
- Cold start to usable UI: under 2 s on a mid-range laptop with a 100k-message store.
- Message list scrolling stays smooth with 100k messages (virtualized, no per-row I/O on the UI thread).
- Memory: under 500 MB resident with one 100k-message account open.
- Works offline for everything inside the sync window; actions queue and replay.
- Accessibility: all controls have automation names; focus order is logical; contrast meets WCAG AA; nothing relies on color alone.

## 6. Glossary
- **Account provider**: an implementation that talks to a mail/calendar/contacts server (IMAP, Graph, DAV).
- **Outbox**: persistent queue of pending local changes and outgoing mail.
- **iTIP**: iCalendar scheduling messages (REQUEST, REPLY, CANCEL).
- **Sync window**: how far back a folder is mirrored locally.
