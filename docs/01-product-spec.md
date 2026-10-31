# 01. Product spec

**Canonical requirements, backlog and current status register.** Last reconciled 2026-10-31 against source and local validation. Sections 4–5 define the work; section 7 records implementation and acceptance gaps; section 8 orders the next deliveries; section 9 records required spikes and their exit criteria. The progress tracker and roadmap are summaries of this register, not competing task lists. Historical execution reports/ADRs remain evidence, not current completion claims.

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
- MAIL-2: Message index: attachment markers, unread dot/bold styling, row separators, starred indicators and a smaller right-aligned received/date stamp on the subject line; sort newest/oldest, largest/smallest, sender A–Z/Z–A and subject A–Z/Z–A before paging, unread-first option, multi-select, bulk actions. Threaded view: DEFERRED unless trivial.
- MAIL-3: Search over headers, body and attachment filenames using SQLite FTS5, with filters (sender, date, folder, has-attachment). Target: under 200 ms for 100k messages (DEFAULT target).
- MAIL-4: Reading pane includes a visually distinct sender card with actual display name/address, selectable identity text, small Copy name/Copy email address icons beside each field with named commands and localized message/received timestamps (including time zone). Missing server receipt time is explicit, never inferred from the sender Date header. To/Cc recipients and message attachment names/sizes are visible, with an account-owned message-scoped attachments workspace for explicit Save/Open/Preview. Body text is selectable in HTML and plain text; hyperlinks confirm the real URL before external opening, using local opaque targets in the browser. It renders sanitized HTML using the active theme’s surface/text/link colors in a webview, with a plain-text alternative toggle. Remote content blocked; "Load once" and "Always for this sender" controls. Links open in the system browser after showing the real URL.
- MAIL-5: Actions: reply, reply all, forward, archive, delete, move, flag, mark read/unread, junk. Reply/forward, Archive, Delete and Star/Unstar are directly visible in the reader toolbar. Opening a message in the visible reader queues Mark read for that message only. Mark unread refreshes the counter and styling and remains unread through body/image/sync refresh until explicitly reopened. Star state persists locally and syncs through queued server flags; toggling retains the current message when still available. Bulk flag/unflag applies the chosen state consistently to the selected messages.
- MAIL-6: Compose opens in its own window (mock "Compose"): From, To/Cc/Bcc with contact autocomplete, Subject, body, attachments, signature, draft autosave to the server Drafts folder.
- MAIL-7: Sending goes through a persistent **outbox** with retry and a short **undo-send** window (DEFAULT 5 s, configurable). Messages are never lost if the app quits mid-send.
- MAIL-8: Compose editor: **DECIDED**, plain text with optional HTML (ADR 0005/0008). Rich editing is not required for v1; mock formatting controls do not expand that scope.
- MAIL-9: **S/MIME**: verify signatures on read and show trust state; sign and encrypt on compose; minimal certificate management UI. V1 supports imported personal software certificates (`.p12`/`.pfx`); smartcards and hardware tokens are deferred beyond v1 (owner decision, ADR 0012). Certificate and private-key storage/integration per OS remains **OPEN** (spike S3).

- MAIL-10: **DECIDED simplified quick reply**: inline plain-text reply with a checked open/close toggle and explicit Send, Discard and Undo send. Closing the toggle retains per-message in-memory text and disables Send/Undo while hidden; reopening follows the current selection. No draft/autosave or S/MIME handling. Quote the selected original message body and subject in plain text, with a visible quote preview and `>` line markers. Use a reply subject without adding a duplicate reply prefix. Encrypted originals require full Reply so quoting preserves MAIL-9 protection; quick reply does not process S/MIME. Clearly show plain-text/no-encryption/no-autosave behavior. Preserve originating-account and reply-thread headers; use the durable outbox, reject sending after an account switch, retain the in-memory text on failure and keep each message’s unsent text separate. While open, selection changes must switch the recipient, subject, thread and quote together; sending rechecks the current selection and waits for its body/quote to be ready. A send already in progress captures its original target and cannot clear or overwrite the next message’s editor. The buffer is not restored after app exit. Full-window Reply remains available for attachments, drafts, signing/encryption and advanced editing.

MAIL-9 draft policy (owner DECIDED, ADR 0015): encrypt server draft bodies/attachments to the selected personal certificate. Until a usable certificate is selected, keep that revision local-only. Replies/forwards quoting decrypted content inherit protection. Headers and local compose JSON remain readable; enabling protection cannot retract earlier server copies or an already-started upload.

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
- CAL-5: **Tasks (owner requested).** Create, edit, complete/reopen and delete standalone tasks; show scheduled/due tasks alongside Calendar and in a task list. Support undated tasks without inventing a calendar time. Persist offline and retain completion state. Proposed fields include due date/time, priority, reminder, recurrence and links to related mail/events; exact field set, recurring completion behavior and provider synchronization are OPEN pending the task-model spike. A task is not automatically a busy calendar appointment.
- CAL-6: **To-dos (owner requested).** Provide quick-capture to-dos and ordered checklists, with item completion and an option to promote an item to a scheduled task. Working interpretation: tasks are actionable records with optional scheduling, while to-dos are lightweight checklist items; use a shared model where practical rather than two unrelated task systems. This distinction is a proposal, not a settled owner decision. Acceptance covers persistence, item ordering, completion/reopening, keyboard operation and no duplicate task creation on promotion/retry.
- CAL-7: **Notes (owner requested; Google Keep-style).** A first-class personal notes workspace associated with Calendar: capture/edit/search text notes and checklists, with proposed labels/colors, pin/archive and optional links to tasks/events/messages. Notes remain usable offline. They are distinct from an event's existing notes field. Google Keep is a UX analogy, not authorization for Google Keep integration, a new cloud service, collaboration or rich-media notes. Final organization, storage/sync format and initial scope are OPEN; reuse CAL-6 checklist behavior where appropriate.
- CAL-8: **Entry colors and appointment type inference (owner requested).** Allow per-entry colors and types such as game/sport, online meeting, physical meeting and birthday, retaining calendar-level colors as a fallback. Show a text label/icon as well as color, support filtering and let the user override both type and color independently. Propose explainable local rules based on structured entry data (e.g. conference metadata, location, categories or birthday source), with cautious title-keyword suggestions only when appropriate. Do not upload calendar content, introduce an AI service, execute/open location links, or silently overwrite an explicit choice. Ambiguous/mixed/unknown entries stay unclassified or offer a suggestion. Taxonomy, rule precedence, confidence/confirmation UX and synchronization mapping are OPEN.
- CAL-9: **Travel buffers and time-to-leave notices (owner requested; design OPEN).** For physical-location entries, optionally reserve travel/arrival buffer time and notify when it is time to leave. Support a manually entered duration without location services. Explore user-selected home/work/other saved origin, explicit current location, or a confirmed preceding physical appointment; never silently assume the user is at home or at the prior appointment. Addresses/location are optional sensitive data; no background location collection, geocoding/routing calls or new provider is authorized by this requirement. See the design options and acceptance boundaries below. Online-only/birthday/all-day entries must not trigger travel automatically.

#### Calendar expansion scope and acceptance

CAL-5–9 are accepted additions to the requirements list and are **queued, not implemented**. Their delivery phase (first Windows release versus a subsequent release), provider capabilities, data model, migrations and UX require an explicit plan/ADR before implementation. Existing CalDAV/Graph event requirements do not establish task/note sync support. Preserve unsupported provider properties and label local-only data honestly. No Google Calendar/People/Keep API adoption is implied; existing API/privacy decisions remain in force. Every new action needs named commands, localized strings, light/dark/accessible presentation and offline/error tests.

Required task/note spike: propose a shared task/checklist/note model and conversions without data loss; investigate applicable standard/provider representations with current documentation and controlled round trips; define ownership, completion/recurrence, reminders, deletion/conflicts, import/export and local-only behavior. Existing calendar event tables/codec must not be counted as delivery of these features.

#### Travel reminder brainstorming (CAL-9; proposals, not selected integrations)

Recommended progression:

1. **Manual/offline first:** user enables travel for one entry, enters travel duration and arrival margin, and chooses whether to display a personal buffer. No address or network service is needed. Keep event start/end unchanged; buffers are private planning metadata unless the user explicitly chooses to publish a busy block.
2. **Optional saved origins:** user supplies home/work or another origin and explicitly selects one per entry or confirms a suggested default. Show what origin will be used. Store it locally only by default and explain that the existing SQLite file is unencrypted; provide edit/remove controls and avoid addresses in logs and notification previews. Do not infer an origin from contact data without confirmation.
3. **Optional route estimates:** only after choosing a routing/geocoding provider, reviewing privacy/licensing/cost/offline behavior and updating the network-policy ADR. Show which origin/destination and travel mode would be disclosed before opt-in. Cache time-stamped estimates and show their age; missing/unavailable routes fall back to manual duration rather than a fabricated estimate. Live traffic is a separate capability, not an assumption.
4. **Optional current location:** request OS permission only on an explicit user action, use a recent fix for the selected trip and show its age/accuracy. No continuous tracking by default. Permission denial, stale location and unavailable hardware must leave manual/saved-origin planning usable.
5. **Optional preceding-entry origin:** suggest the previous confirmed physical appointment's location only after checking timing/overlap; ask the user to confirm it. Remote meetings, holidays, working-from-home patterns and a calendar entry alone do not establish the user's actual location.

Calculation proposal: `leave at = event start - travel duration - arrival margin`; an optional heads-up is `leave at - reminder lead`. Keep travel mode (walk/cycle/drive/transit), parking/accessibility/setup allowance and return buffer explicit if supported. Present duration/source and uncertainty; never promise on-time arrival. Recompute or cancel notices when an entry/location/origin changes, recurrence instances are edited, or the app resumes after sleep. Use NodaTime for event/origin/destination time zones and DST; deduplicate persisted reminders across restart. Define handling of already-past departure, overlapping trips, no route and offline operation before enabling automated notices. Do not send messages, alter shared invitations or expose home/current location to attendees automatically.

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

### 4.10 Presentation (UX)
- UX-1: Use `mocks/New-UI.html` as a structural/visual guide across implemented screens, preserving existing features. Keep Avalonia Fluent, native desktop chrome, localization, keyboard commands and privacy controls. No pixel-for-pixel copy, web shell or mock-only functionality (owner DECIDED, ADR 0016).
- UX-2: Persist System/Light/Dark appearance, apply it across app windows and dialogs, and switch without resetting compose data, selection or pane widths. Authored HTML mail retains its own colors.
- UX-3: Both mailbox/header and header/reader dividers support mouse dragging, keyboard adjustment and reset. Preserve widths through compact-layout transitions. Cross-restart width persistence is a follow-up, not a completed feature.
- UX-4: Validate all implemented screens/states at the 1024×768 logical main-window minimum, in both themes, with keyboard, screen readers, scaling, contrast and long translations. Keep compose actions accessible while editor/options scroll.

### 4.11 Attachment security follow-ups (SEC; queued by owner)

These are planned requirements, not current protection. Existing ATT-7 remains the shipped baseline. Backend/policy details requiring a spike must be settled with evidence/ADR before adoption. No content-upload service is authorized.

- SEC-1 (formerly B-01): Centralize attachment export/launch policy across Windows, macOS and Linux. Prevent direct launching of executable/script/installer/shortcut and active-content categories; preserve explicit Save with an appropriate warning. Assess filename, declared type and detected content, including disguises/mismatches. Integrate Windows origin evidence and Attachment Execution Services for Save and temporary Open; investigate and validate macOS and Linux native origin/trust/launch controls rather than assuming Windows-equivalent protection. Include macOS applications/packages/binaries/scripts and Linux ELF/scripts/desktop launchers, executable permissions and file-handler risks. Honor policy/validation failures and define behavior for destinations that cannot preserve origin evidence. Tests on each platform prove blocked paths never invoke the launcher. Missing malware scanning or native trust support must be shown truthfully, never treated as clean. Do not describe origin marking as guaranteed antivirus scanning; scanner selection/verdict behavior belongs to SEC-2/S9.
- SEC-2 (formerly B-03): Add a local malware-scanning boundary with distinct blocked, checked-with-no-detection, unavailable, failed and unscannable states. Bind verdicts to content hash, scanner/version and scan time; invalidate appropriately. Cover controlled EICAR, failure and encrypted/unsupported cases. Never label unavailable as clean; never upload contents or log private metadata. Select/validate the Windows backend and its interaction with independently configured antivirus policy before adoption.
- SEC-3 (formerly B-04): Move native image decoding into a constrained, killable worker. Validate actual filesystem/network/process restrictions, input/output/pixel/memory/CPU/concurrency limits, timeout and crash recovery. Process separation alone is not a sandbox. Assess inline/CID/browser image decoding separately.
- SEC-4 (formerly B-05; S7): Embedded PDF preview remains post-launch. Require a maintained pinned backend/native ABI, isolation, bounded hostile/encrypted/large-page fixtures, no scripts/actions/external fetch, license review and accessible UI before adoption. Explicit Save/Open remains available under ATT-5/7.
- SEC-5 (formerly B-06): Broaden hostile-content acceptance across misleading names, signature/type mismatch, macros, encrypted archives, malformed/oversized images, scanner failure, origin-marking failure and worker failure. No automatic execution or archive extraction. Evaluate decrypted S/MIME attachments too; a signature is not a malware verdict.
- SEC-6: Close native HTML release acceptance: realistic approved newsletter corpus, script/remote-blocking cases, repeated normal-window close/cancel/detach and link handling. Preserve mandatory sanitization/CSP/plain fallback. Other-platform native acceptance gates each later platform release. The owner keeps the real-newsletter corpus pending.

### 4.12 Query performance and engineering quality
- PERF-1 (formerly B-02): Benchmark exact application queries for account/sender/type/direction/date/size combinations, grouping, filename substring search, counts, first/deep pages and concurrent writes, with skewed senders and multiple accounts. Add only measured forward-migration indexes; align comparison/index collations; reduce empty-search/count overhead and use stable cursor pagination where appropriate. Preserve substring semantics and account ownership; measure database size/write cost. Denormalization needs evidence and integrity/backfill tests. This extends STORE-3 and the section 5 targets, rather than promising every query is fast because indexes exist.
- QUAL-1: Keep pinned shared analyzers, NuGet Audit, formatting, tests and redacted history/worktree secret scanning in local/CI checks. Security/nullable/high-critical dependency findings gate checks; address remaining non-gating maintainability warnings in focused changes. Native/runtime/logic security requires separate evidence.
- REL-1: Run active Windows/macOS/Linux CI, secret scanning and Nextcloud checks for the release candidate; retain artifacts and commit-specific evidence. Windows 11 x64 releases first. Native acceptance gates each OS separately. Linux Radicale investigation remains explicitly owner-deferred/manual; a skipped job is not a pass. Distribution/signing/auto-update policy remains deferred.

## 5. Non-functional requirements (DEFAULT targets, adjust with evidence)
- Cold start to usable UI: under 2 s on a mid-range laptop with a 100k-message store.
- Message list scrolling stays smooth with 100k messages (virtualized, no per-row I/O on the UI thread).
- Memory: under 500 MB resident with one 100k-message account open.
- Works offline for everything inside the sync window; actions queue and replay.
- Accessibility: all controls have automation names; focus order is logical; contrast meets WCAG AA; nothing relies on color alone.

These targets are tracked as NFR-1 (startup), NFR-2 (scrolling), NFR-3 (memory), NFR-4 (offline/replay), and NFR-5 (accessibility), respectively, in section 7.

## 6. Glossary
- **Account provider**: an implementation that talks to a mail/calendar/contacts server (IMAP, Graph, DAV).
- **Outbox**: persistent queue of pending local changes and outgoing mail.
- **iTIP**: iCalendar scheduling messages (REQUEST, REPLY, CANCEL).
- **Sync window**: how far back a folder is mirrored locally.

## 7. Current implementation and acceptance register

Status meanings: **Implemented** = the named behavior exists with local evidence, not blanket release approval; **Partial** = code/foundation exists but part of the requirement is missing; **Not built** = no usable application flow; **Queued** = accepted follow-up, not started; **Deferred** = owner explicitly moved it outside current scope. **Every release still needs REL-1 and applicable acceptance gates.** Decision status (DECIDED/DEFAULT/OPEN) is separate from implementation status.

### 7.1 Accounts and mail

| ID | Status | Completed | Missing / acceptance still required |
|---|---|---|---|
| ACC-1 | Partial | Multiple IMAP accounts, TLS password setup/test/selection, remembered active account, Google browser PKCE/state and renewable grants/reconnect | Registered Google client and real-provider acceptance; other consumer OAuth flows; Microsoft Graph/M365 application implementation |
| ACC-2 | Not built | Controlled DAV interoperability spike and interfaces | Production per-account DAV setup/discovery, credential ownership, persistence and sync integration |
| ACC-3 | Implemented | Account/folder headers/window/full policies, inheritance, UI and persisted enforcement | Broader provider interoperability; offline/large-data acceptance |
| ACC-4 | Partial | Durable polling, resumable identities/cursors/pages, error/retry state, sync footer, IDLE wakeups and bounded account connection leases | CONDSTORE/QRESYNC state/delta handling; fuller per-account error/status UX and real-server corner cases |
| ACC-5 | Partial | Service account removal, OS-secret removal and account-owned database cleanup | User-facing remove action/confirmation and end-to-end removal during active sync/download |
| ACC-6 | Implemented | Provider autoconfig/ISPDB/MX, bounded XML/DNS, domain-only disclosure, editable review/manual fallback and deterministic tests | Real-provider/platform acceptance; no discovery hit is treated as authenticated success |
| MAIL-1 | Partial | Folder hierarchy/Inbox roles, localized unread badges and immediate count refresh after queued actions, preserving selection | Provider-label presentation where supported; broader native acceptance |
| MAIL-2 | Implemented | Sort date/sender/subject/size, unread-first, multi-selection, bulk actions and paged reads | Native keyboard/state acceptance; threaded grouping remains deferred |
| MAIL-3 | Implemented | FTS5 headers/body/attachment names and combined sender/date/folder/attachment filters; production-schema query benchmark | Current-build/end-to-end large-store acceptance and PERF-1; not attachment-content search |
| MAIL-4 | Partial | Sanitizer/host policy/CSP, native webview, plain fallback/toggle, remote block/load once/sender permission, link confirmation | SEC-6 real corpus and normal-window lifecycle; later-OS native acceptance |
| MAIL-5 | Implemented | Visible Reply/Forward/Archive/Delete/Star-Unstar toolbar, persisted star indicators and selection retention; reply-all/move/read-unread/junk, account-owned queued/bulk operations and visible-reader read/unread state/count refresh | Broader provider special-folder/failure acceptance; no automatic expunge |
| MAIL-10 | Implemented | Inline plain-text reply, selection-following recipient/subject/thread, quoted original subject/body and preview, per-message in-memory text, explicit Send/Discard/Undo, original-account capture, durable outbox and failure retention; no draft or S/MIME processing | Native keyboard/provider/scaling acceptance; no restart recovery by owner scope |
| MAIL-6 | Partial | Separate compose window, read-only originating-account From identity, To/Cc/Bcc, local recipient suggestions, subject/body/attachments/signature, local/server draft revisions, encrypted drafts to self/local-only fallback, reopen/discard | Richer recipient UX and production Drafts interoperability; contacts sync is not available |
| MAIL-7 | Implemented | Durable SMTP outbox, configurable undo deadline, known-failure retry, uncertain-delivery review and transactional recovery preserving edited drafts | Real-provider failure/restart acceptance; never automatically replay uncertain delivery |
| MAIL-8 | Implemented | Plain-text editor and MIME generation | Optional HTML compose output is not exposed; rich editing is outside required v1 scope |
| MAIL-9 | Partial | Windows imported personal certificates, explicit signer selection, native non-exportable signing/encryption, read/decrypt/trust snapshot, protected draft policy and generated-key tests | Cached trust revalidation, real chains/recipient interoperability, lifecycle/error/a11y UX; macOS/Linux key integration later; hardware tokens deferred |

### 7.2 Calendar, invites and contacts

| ID | Status | Completed | Missing / acceptance still required |
|---|---|---|---|
| INV-1 | Not built | MIME/calendar boundary foundations only | Invite detection/card with details and response actions |
| INV-2 | Not built | Mail sending foundation | iTIP reply generation/provider response, transactional local calendar update and duplicate handling |
| INV-3 | Not built | Recurrence expansion foundation | Persisted-calendar conflict calculation and warning |
| INV-4 | Not built | Provider interfaces | Own-day panel, supported attendee free/busy, explicit Unknown and data-backed suggestions |
| INV-5 | Not built | Compose/reply foundation | Suggested-time reply workflow; protocol counter-proposals remain deferred |
| CAL-1 | Not built | Navigation intentionally disabled | Usable day/week/month views, mini calendar, multi-calendar colors and keyboard navigation |
| CAL-2 | Partial | iCal.NET codec handles creation/expansion, recurrence exceptions and bounded source preservation | App persistence/CRUD, reminders/notifications, attendee/location/notes editing and hostile-input acceptance |
| CAL-3 | Partial | NodaTime boundary, DST/all-day/floating/Windows-zone mapping tests; rejects ambiguous new times | User-facing viewer/event zone display and broader custom VTIMEZONE acceptance |
| CAL-4 | Partial | Raw iCalendar preservation and document codec; controlled DAV round trips | Local calendar persistence, import/export UI and production CalDAV/Graph sync |
| CAL-5 | Queued | Requirements recorded only | Task model/phase/provider spike, offline persistence, task list/calendar presentation, completion and reminder/recurrence behavior |
| CAL-6 | Queued | Working task/to-do distinction proposed only | Shared checklist model, quick capture/order/complete/reopen and safe promotion to tasks; confirm semantics |
| CAL-7 | Queued | Keep-style concept recorded only | Personal notes workspace, storage/search/checklists/organization, local-only/sync decision and linked-item UX; no Keep integration selected |
| CAL-8 | Queued | Calendar-level color requirement already exists under CAL-1; no type inference implemented | Per-entry color/type UI, accessible labels, explicit overrides, explainable local inference rules and provider mapping |
| CAL-9 | Queued | Manual/saved-origin/current-location design options recorded only | Phase/privacy/network/provider decisions, personal buffers, persisted leave notices, zone/recurrence/offline/location-failure acceptance |
| CON-1 | Not built | Contacts navigation intentionally disabled | Alphabetical list, search and detail UI |
| CON-2 | Partial | Initial schema/contact-address storage foundations | Complete persisted/editable fields, photos, social/messaging handles and UI; no in-app messaging |
| CON-3 | Not built | Mail/attachment query foundations | Contact detail sections and contact-filtered attachment navigation/counts |
| CON-4 | Partial | Account-owned local contact/seen-address suggestions and selection in compose | Full contact-management integration and recipient-completion UX |
| CON-5 | Not built | Controlled CardDAV spike/interfaces | Production CardDAV/Graph sync and vCard import/export flows |

Production `App.Dav` and `App.Graph` contain project shells, not implemented account providers. `spikes/App.DavSpike` is interoperability evidence, not application sync. Calendar source is currently `CalendarDocumentCodec`, not a usable calendar workspace.

### 7.3 Attachments, interaction and localization

| ID | Status | Completed | Missing / acceptance still required |
|---|---|---|---|
| ATT-1 | Implemented | File-first rows/cards, readable localized sizes/types/dates with zone, sender/subject context and Go to email across views | Broader native/scaling acceptance; unknown metadata is explicitly unavailable, not invented |
| ATT-2 | Implemented | List/grid/sender grouping, local initials avatar, available display name plus address, page count and account/filter-scoped full sender total across pages | Broader native acceptance; names are untrusted header labels and fall back to addresses; no remote avatar fetch |
| ATT-3 | Implemented | Direction/type/sender/date/size filters, combined query, sort and counts | PERF-1 scale/query tuning and native layout acceptance |
| ATT-4 | Implemented | Case-insensitive filename substring search | PERF-1 large-data acceptance; file-content search remains deferred |
| ATT-5 | Implemented | PNG/JPEG preview, explicit Save/Open, Go to email and complete localized date/type/size/sender/subject details | Native preview/security acceptance and SEC-1 handoff remain open; PDF preview post-launch |
| ATT-6 | Implemented | One row per occurrence, content-hash deduplication, references/cleanup and account ownership | Large cached-byte, concurrency and removal/retention acceptance |
| ATT-7 | Partial | Explicit confirmed temporary Open, filename sanitation and no automatic execution | Generic warning is the current baseline; SEC-1 origin/trust handling and category restrictions are not built; no integrated malware verdict |
| ATT-8 | Implemented | Background bounded PNG/JPEG thumbnails cached in SQLite, first frame/metadata stripping | SEC-3 process restrictions/hard timeout and SEC-5 expanded hostile corpus; no PDF or other-codec preview |
| KEY-1 | Partial | Named command infrastructure, Tab paths, command/help windows and headless action tests | Full first-run help, screen-reader/focus coverage and target keymap actions (including export/next-unread/expunge where in scope) |
| KEY-2 | Partial | Alpine-inspired context defaults and generated help | Full target map in UX spec is not all implemented; document/validate each remaining action before binding |
| KEY-3 | Implemented | Editable JSON keymap, normalized conflict/unknown-command checks and safe fallback retaining invalid overrides | Broader native key combinations/platform acceptance |
| KEY-4 | Implemented | Text editing preserves standard shortcuts; safe compose send alternative | Native editor/IME/scaling acceptance |
| KEY-5 | Implemented | Searchable command bar lists named commands and unavailable state | Native accessibility/focus acceptance |
| I18N-1 | Implemented | OS language default, persisted picker and runtime switch | Human language and full-screen native acceptance |
| I18N-2 | Implemented | Resource-based labels/fallback and satellite discovery without code changes; 322-key neutral es/fr/sw drafts | Assign human reviewers and sign off all launch translations; fixture languages are not supported complete translations |
| I18N-3 | Partial | SmartFormat plurals, culture propagation, RTL FlowDirection and tests | Attachment sizes/types/dates/counts now format and refresh in the selected culture; remaining work is whole-app formatting/sorting audit and human language acceptance |
| I18N-4 | Partial | Pseudo/Arabic/Japanese/Russian fixtures and headless relocalization/RTL tests | Full CI visual matrix and expanded/RTL/CJK native screenshots/layout review |
| I18N-5 | Implemented | Localization changes app chrome, not message bodies | Preserve this boundary in future features |

### 7.4 Storage, appearance, hardening and release

| ID | Status | Completed | Missing / acceptance still required |
|---|---|---|---|
| STORE-1 | Partial | One SQLite/WAL file for mail, bodies, attachment bytes and settings; configurable app-data path; calendar/contact schema foundations | Operational Calendar/Contacts persistence and usable workflows |
| STORE-2 | Implemented | Deliberately unencrypted DB; OS secret-store adapters with no portable file fallback | Later-OS native certificate/secret acceptance; local bodies/drafts are not encrypted at rest |
| STORE-3 | Implemented | Forward migrations, newer-schema refusal, pre-upgrade backup and populated-upgrade tests | Every future migration, including PERF-1, needs equivalent evidence |
| STORE-4 | Partial | Server-deletion reconciliation and retention off by default | Per-account retention editor/policy acceptance when scheduled |
| STORE-5 | Implemented | Integrity check, vacuum and per-account storage usage UI | Realistic large cached-byte workload/maintenance responsiveness |
| UX-1 | Implemented | Mock-guided top navigation and restyle of Mail, Attachments, compose, settings, setup and shared dialogs | Owner visual review and UX-4; intentionally unavailable Calendar/Contacts are not fake implementations |
| UX-2 | Implemented | Saved System/Light/Dark, startup application and live resource changes without view recreation | UX-4 scaling/contrast/other-platform native acceptance |
| UX-3 | Implemented | Two draggable/keyboard dividers, compact-transition retention and named focus/reset actions | Cross-restart width persistence remains follow-up |
| UX-4 | Partial | Minimum-size navigation/divider/folder/grouped-file tests, 800×600 sticky compose-footer test, localized metadata/keyboard/name checks and Windows synthetic visual checks | All screens/states in both themes, translations, high contrast/scaling and screen-reader acceptance |
| SEC-1 | Queued | Current ATT-7 baseline only | Whole centralized handoff/origin/category policy requirement |
| SEC-2 | Queued | No app-integrated scanner | Backend spike and complete scan-state/verdict lifecycle |
| SEC-3 | Queued | In-process decoder with size/dimension/pixel/memory bounds | Restricted worker, hard timeout/crash recovery and inline-image assessment |
| SEC-4 | Deferred | Candidate library evaluation only; no PDF viewer/backend installed | Post-launch S7 evidence and adoption decision |
| SEC-5 | Partial | Oversized/mismatched PNG/JPEG and metadata tests; synthetic HTML cases | Expanded attachment/scanner/origin/worker corpus after SEC-1/2/3 |
| SEC-6 | Partial | Mandatory view guard and 40 passing Windows synthetic native cases with zero observed loopback connections/HTTP | Approved real newsletters (owner pending), normal-window lifecycle and later-OS evidence |
| PERF-1 | Queued | Existing indexes plus read-only 100k-message/25k-attachment SQL investigation | Exact app-runtime matrix, measured migration and query/pagination/count improvements |
| QUAL-1 | Partial | Pinned analyzers/audit/format/tests/Gitleaks and local/CI entry points; current checks pass | Existing non-gating warning debt and separate native/logic security review |
| REL-1 | Partial | Active platform/security/Nextcloud workflows; older commits have CI evidence | Fresh remote results for this revision, Windows release gates; Linux Radicale remains owner-deferred/manual |
| NFR-1 | Partial | Startup lazy initialization/probes | Under-two-second controlled cold start not met/certified; later synthetic median 2,058.42 ms with unflushed OS caches |
| NFR-2 | Partial | Virtualized rows; 500-loaded-row synthetic scrolling with concurrent SQLite writes and ≤8 realized containers | GPU presentation/smoothness and live-provider UI refresh; callback P95 32.52–33.33 ms is not frame certification |
| NFR-3 | Partial | Observed desktop process working set ~187–188 MB in later synthetic runs | Total native child-process/browser memory, heavy cached blobs and representative release workload |
| NFR-4 | Partial | Cached mail/attachments, persisted drafts/outbox/operations and durable replay | Complete cache misses/error/partial states and Calendar/Contacts/offline/provider acceptance |
| NFR-5 | Partial | Many automation names, localization/keyboard tests, shared theme and contrast improvements | Full screen-reader/focus/contrast/text-scaling audit; no blanket accessibility pass |

### 7.5 Evidence and explicitly excluded work

Current local evidence: Release build, audited restore, whitespace checks and redacted Gitleaks history/worktree scans pass; **215 tests pass and one Linux-specific test is skipped on Windows** (Core 11, Data 9, Sync 4, Integration 115 passed/1 skipped, UI 76). These counts are revision-specific local evidence, not fresh remote CI. Non-security analyzer warnings remain. See [UI completeness execution](ui-completeness-execution-2026-10-31.md), [redesign execution](ui-redesign-execution-2026-10-30.md), [mail/native/performance execution](remaining-work-execution-2026-10-30.md), [quality policy](code-quality-and-security.md) and [security/query assessment](ui-index-and-attachment-security-review-2026-10-30.md).

Owner-deferred/outside current delivery: Linux Radicale investigation, embedded PDF preview/S7, additional preview codecs, smartcards/hardware tokens, unified inbox, threaded grouping unless cheap, per-account post-server-deletion retention setting, distribution/signing/auto-update, mobile/touch heads, rich compose editing, Google Calendar/People APIs, PGP, attachment-content search, contact merge/deduplication, messaging/channel detection and protocol counter-proposals. Telemetry/built-in AI/web-client/server-product features are non-goals, not an approved future backlog. The real-newsletter corpus and Google client registration are explicitly unavailable/pending; controlled tests continue.

## 8. Concrete next deliveries

This is the single ordered work queue; roadmap milestones explain dependencies rather than maintaining another queue.

1. **Implemented-UI completeness delivery: locally completed 2026-10-31** (MAIL-1/6, ATT-1/2/5, I18N-3, UX-4 subset): unread badges and selection-safe refresh, original-account From field, localized attachment metadata, sender name/address/initials and truthful cross-page totals are implemented. Loading/error/page-range feedback and keyboard selection have tests, including 1024×768, light/dark and expanded/RTL/launch-locale fixtures. [Execution evidence](ui-completeness-execution-2026-10-31.md). Formal screen-reader/high-contrast/scaling/human-language and later-platform acceptance remain in delivery 8; KEY-1/2 target actions without implementations remain open. Owner follow-ups add the Light/Dark switch, readable/selectable reader, native lifecycle and opaque-link fixes, adjustable attachment divider, message markers/dates/separators, directional sorting, read-state/count behavior, sender copy icons, To/Cc recipients, message attachments, simplified quick reply and a manual Sync now button. Next implementation work is delivery 2 / S8. Calendar/Contacts stay disabled.
2. **Harden attachment handoff** (SEC-1/5, ATT-7): define centralized cross-platform policy, add Windows/macOS/Linux trust/origin/launch adapters as validated by S8, and localized failure/blocked states. Test temporary and saved destinations and prove blocked paths never launch on each supported OS. Preserve no automatic extraction/execution. Windows ships first; validated equivalent policy enforcement and truthful unsupported states gate the later macOS/Linux releases.
3. **Tune measured database paths** (PERF-1): reproduce exact queries with the app's SQLite runtime, multi-account/skewed fixtures and concurrent writes; record before/after plans/timings, add the minimal forward migration, align sender collation, remove empty-search work, then improve count/paging behavior. Verify ownership and upgrade rollback/recovery invariants.
4. **Finish mail reliability/certificate gaps** (ACC-4/5, MAIL-6/7/9): add account removal confirmation/cancellation, QRESYNC state/deltas and fallback, current-trust revalidation and certificate lifecycle/error UX; extend controlled Drafts/SMTP tests. Real Google testing waits for registration and real mailbox testing for an authorized disposable account.
5. **Run scanner/decoder hardening slices** (SEC-2/3/5): choose the local scanner with written evidence, implement truthful scan states, then constrained image worker/timeouts and hostile fixtures. Keep PDF behind deferred S7.
6. **Deliver the first usable local Calendar slice** (CAL-1/2/3/4): persistence/repositories and migrations, local create/edit/delete and date/zone model, then day/week/month navigation, recurrence exceptions and import/export. Evaluate hostile recurrence/custom zones before normal untrusted sync. Only then enable Calendar navigation. Before extending its schema, run the CAL-5–9 task/to-do/note/type/travel design spike and agree delivery phases; prioritize a shared task/checklist foundation and manual/offline travel buffers before any optional routing/location integration. Queuing these features does not authorize external services or silently expand the first release gate.
7. **Build invites, production DAV and Contacts, then Graph** (INV-1–5, ACC-2, CON-1–5, remaining CAL-4/ACC-1): invite response/conflicts/reminders, authenticated DAV discovery/deltas/persistence, Contacts/vCard/contact-linked mail/files, and Graph/MSAL mail/calendar/contacts/free-busy. Preserve roadmap dependencies and independent interoperability evidence.
8. **Close release gates continuously and on the final candidate** (REL-1, SEC-6, UX-4, I18N, NFR-1–5, QUAL-1): fresh active CI; owner-approved newsletter/lifecycle corpus when available; language reviewer sign-off; cold startup/scrolling/whole-process memory and large-byte tests; native accessibility and platform acceptance. macOS/Linux native gates apply to their later releases. Do not treat local passing tests or the UI restyle as a v1 release approval.

## 9. Spikes needed and remaining validation gates

A spike resolves an uncertain design, integration or safety question with a small reproducible experiment and a written decision. It is not permission to build a deferred feature or a substitute for production implementation. Preserve S1–S7 identifiers from the original roadmap; add new investigations here rather than maintaining another register. No spike is claimed complete solely because its project compiles.

Every open design spike must deliver: the question/options considered; a bounded prototype or fixture; current primary-source API/version/license evidence for any candidate dependency; measured results and failure cases; privacy/security/platform constraints; and an ADR selecting an approach or explicitly leaving it OPEN. Record affected requirement IDs and follow-up tests/migrations. Validation-only follow-ups can append evidence to the existing ADR without reopening an owner-decided choice. Assign an implementer when scheduled; none is assigned by this register.

### 9.1 Original spikes

| ID | Requirement / decision to resolve | Current evidence and status | Exit criteria / work unblocked |
|---|---|---|---|
| S1 | MAIL-4, SEC-6: native HTML safety, compatibility and lifecycle | **Open acceptance.** Selected WebView host/guard works; 40 Windows synthetic cases pass. Owner-approved real newsletters remain pending | Render the original target of 20 approved representative newsletters; document layout, scripts/remote blocking, links, fallback and repeated normal-window close/cancel/detach. Validate Windows first and each later OS before its release; retain runtime/license evidence. Closes native-reader release risk, not every browser vulnerability |
| S2 | ACC-2, CAL-4, CON-5: production DAV transport, discovery and delta/conflict behavior | **Open integration.** Controlled Nextcloud/Radicale round trips exist; application DAV provider is absent. Linux Radicale investigation is owner-deferred | ADR for transport/capability mapping; controlled create/update/delete on both selected servers; discovery/auth, ETag/sync-token invalidation, pagination, deletion, retry/conflict and unsupported-capability cases with local persistence. Keep deferred Linux diagnostics separate from a pass; do not require new hosted-provider access without authorization. Unblocks production DAV |
| S3 | STORE-2, MAIL-9: OS secrets and certificate/key lifecycle | **Open acceptance.** OS adapters and Windows non-exportable software-key import/sign/encrypt/read exist | Real certificate chains and recipient interoperability; restart/import/update/remove/expiry/missing-key/error/current-trust behavior; demonstrate no unintended certificate downloads and no export/log leakage. Validate later-OS native keys before those releases. Missing Linux Secret Service must fail clearly; no file-secret fallback. Unblocks certificate release acceptance |
| S4 | MAIL-6/8, KEY/I18N: compose round trips and native editing | **Direction resolved; acceptance open.** Plain-text compose/MIME/draft tests exist; rich editor is not required | Controlled server draft/MIME/attachments/threading/protected-draft round trips plus native RTL/IME/keyboard/accessibility evidence. Keep optional HTML separate from the accepted plain-text baseline. Unblocks compose acceptance, not a new editor-library selection |
| S5 | I18N-1–4: formatter and translation workflow | **Technical choice resolved.** SmartFormat/resources/plural tests and workflow exist; human sign-off pending | Retain plural/fallback/format evidence; assign reviewers and review es/fr/sw, expanded/RTL/CJK layouts and localized dates/sizes/sorting. Human review is a release activity, not something an automated formatter spike can certify |
| S6 | PERF-1, NFR-1–3: startup, search, virtualization and workload limits | **Open acceptance.** Query and synthetic startup/scroll/memory measurements exist; controlled cold-start target is not met/certified | Repeatable 100k-message scenarios, cold-start method, exact-runtime query plans, GPU/presentation evidence, live refresh and realistic cached blobs, including native child memory. Meet targets or obtain an explicit evidence-backed target revision. S14 supplies the query/index portion |
| S7 | SEC-4: embedded PDF backend and security boundary | **Owner-deferred; post-launch.** PdfLibCore is an evaluated candidate only | Maintained pinned PDFium/backend/ABI and RID evidence, licenses, restricted rendering prototype, malformed/encrypted/huge-page cases, bounded resources and killable timeout/crash handling; no scripts/actions/network. Accessible localized viewer prototype. No adoption or PDF implementation until scheduled and decided |

### 9.2 Additional design spikes

| ID | Linked requirements / question | Required experiment and exit decision | Current state / dependency |
|---|---|---|---|
| S8 | SEC-1/5, ATT-7: how should attachment handoff defend against malware/unsafe execution on Windows, macOS and Linux? | Prototype shared export/launch policy with per-OS adapters in disposable directories. Validate Windows Attachment Execution Services/origin handling; investigate macOS quarantine/native trust/launch behavior and Linux origin metadata, executable permissions and desktop/file-handler behavior without assuming equivalent guarantees. Cover platform-native binaries, applications/packages/installers, scripts, shortcuts/desktop launchers, active documents and disguised types; policy rejection, missing trust/scanner support, file altered/deleted during validation, temporary Open and Save, and local/network/removable filesystems that lose metadata. On each OS prove blocked paths never invoke any launcher/handler and no execution, permission elevation or archive extraction happens automatically. Decide failure states, cleanup and the interface to S9 scanning; neither native trust success nor origin metadata is a clean malware verdict | **Not started.** Cross-platform investigation; Windows delivery first, macOS/Linux acceptance before their releases. Keep explicit Save under the chosen policy and show unavailable protection honestly |
| S9 | SEC-2/5: which local scanning integration is dependable and private on each OS? | Compare available local OS/registered-scanner integration on Windows, macOS and Linux using current docs and controlled EICAR/benign fixtures. Do not assume an installed or supported scanner on any platform. Test absent/disabled scanner, timeout, no detection, detection, encrypted/unsupported files, changed content and scanner-version changes. Decide per-platform API/backend, verdict lifetime/cache, privacy and truthful user states; no cloud upload integration | **Not started.** After S8 boundary design; before scanner implementation on the relevant OS |
| S10 | SEC-3/5, ATT-8: what restrictions can the image worker actually enforce? | Demonstrate a worker unable to use unauthorized filesystem/network/process capabilities; enforce memory/CPU/input/output/pixel/concurrency budgets and wall timeout. Force crash/hang and verify recovery, cancellation and cleanup. Allow only selected raster codecs/delegates; separately assess CID/browser decoding. Record platform limitations and packaging costs | **Not started.** Before claiming isolated preview protection; existing in-process bounds remain the baseline |
| S11 | CAL-5/6/7: one coherent task/to-do/note model and sync boundary? | Prototype shared checklist/task/note ownership, ordering, links, completion/reopen, optional dates, recurring tasks, reminders and conversion without duplicates/data loss. Test offline edits/deletes/conflicts and migration/restart behavior. Verify candidate standard/provider representations with current documentation and controlled round trips; decide local-only versus supported sync and delivery phases. Keep Google Keep an analogy, not an adopted API | **Not started.** Before extending Calendar schema for tasks/notes; feeds CAL-5–7 planning |
| S12 | CAL-8: explainable entry-type inference and accessible colors? | Use synthetic events covering game/sport, online, physical, birthday, missing and conflicting data. Compare structured-field rules with cautious local keyword suggestions; support mixed activity/location characteristics. Demonstrate manual type/color override persistence, reason/uncertainty display, no content upload, no opening arbitrary location links and provider round-trip preservation. Decide taxonomy, precedence, default colors and inference confirmation behavior | **Not started.** After event/task schema direction; before automatic classification |
| S13 | CAL-9: travel model, origin/privacy and dependable leave notices? | First prototype manual duration/arrival margin with private buffers and persisted deduplicated notifications; test zones/DST, recurring exceptions, changed/cancelled events, overlap, past departure and sleep/restart/offline. Compare saved/manual origins, explicit current fix and confirmed previous location. Separately assess routing/geocoding accuracy, licensing/cost, disclosure, stale/unavailable estimates and permission denial. Decide first delivery phase; any external provider/network-policy change needs an explicit ADR and opt-in before use | **Not started.** Manual model can proceed after Calendar/reminder foundations; routing/current-location integration stays OPEN and is not authorized by brainstorming |
| S14 | PERF-1: which indexes/query changes improve actual attachment workloads? | Reproduce exact Microsoft.Data.Sqlite queries on skewed multi-account fixtures with concurrent writes. Compare plans/timings for sender collation, account traversal, filters, substring matching, counts and deep pages; measure write/size cost. Decide minimal composite/partial indexes, pagination/count strategy and whether denormalization is justified. Include account isolation and populated forward-upgrade tests | **Preliminary read-only evidence only.** Before database tuning migration; supports S6 without duplicating its whole-app performance gate |
| S15 | CAL-2/3/4, INV: are recurrence/custom-zone inputs bounded and semantically correct? | Extend the codec fixtures with hostile/large recurrence, custom VTIMEZONE, exceptions/cancellations, floating/all-day/DST cases and malformed imports. Determine real parser/expansion limits, cancellation and crash/timeout containment; an elapsed check between yielded occurrences is not a hard parser timeout. Decide supported input/failure behavior and preservation of unknown data | **Not started beyond existing codec tests.** Before normal untrusted calendar import/sync/invite processing |
| S16 | ACC-1/2, CAL-4, CON-2/5, INV-4: provider-specific Graph/vCard capabilities and ownership? | Verify chosen SDK/library APIs, licenses and permission/capability mappings against current primary docs; controlled fixtures for opaque IDs, paging/deltas, token invalidation, conflicts, contact multi-values/social handles, unknown-property preservation and free/busy unavailable states. Decide minimal provider boundaries and vCard representation before implementation. Keep registrations/consent and real provider access explicit | **Not started.** Before relevant production Graph/contact-provider implementation; does not reopen Graph-only M365 or deferred Google Calendar/People decisions |

### 9.3 Scheduling and non-spike work

Use section 8 as the only delivery queue. S8 gates attachment handoff; S14 gates query migration; S9/S10 gate scanning/decoder claims; S11/S15 precede affected Calendar schema/import work; S12/S13 gate optional automation; S2/S16 precede their production providers. S1/S3/S4/S5/S6 evidence closes continuously toward release. S7 and the Linux Radicale investigation stay deferred.

Unread badges, a visible From field, missing metadata, ordinary screen styling, key bindings and account-removal confirmation are implementation tasks with acceptance tests, not reasons to invent new research spikes. Fresh CI, human translation review and full accessibility review are validation activities. A blocked optional corpus/registration does not prevent independent controlled work, and passing a spike does not mark its linked feature complete.
