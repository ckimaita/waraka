# 01. Product spec

**Canonical requirements, backlog and current status register.** Last reconciled 2026-10-30 against source and local validation. Sections 4–5 define the work; section 7 records implementation and acceptance gaps; section 8 orders the next deliveries. The progress tracker and roadmap are summaries of this register, not competing task lists. Historical execution reports/ADRs remain evidence, not current completion claims.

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

- SEC-1 (formerly B-01): Centralize attachment export/launch policy. Prevent direct launching of executable/script/installer/shortcut and active-content categories; preserve explicit Save with an appropriate warning. Assess filename, declared type and detected content, including disguises/mismatches. Integrate Windows origin evidence and Attachment Execution Services for Save and temporary Open. Honor policy/validation failures and define behavior for destinations that cannot preserve origin evidence. Tests prove blocked paths never invoke the launcher. Do not describe origin marking as guaranteed antivirus scanning.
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
| MAIL-1 | Partial | Folder hierarchy/Inbox roles and computed unread counts | Display unread badges in folder list; provider-label presentation where supported |
| MAIL-2 | Implemented | Sort date/sender/subject/size, unread-first, multi-selection, bulk actions and paged reads | Native keyboard/state acceptance; threaded grouping remains deferred |
| MAIL-3 | Implemented | FTS5 headers/body/attachment names and combined sender/date/folder/attachment filters; production-schema query benchmark | Current-build/end-to-end large-store acceptance and PERF-1; not attachment-content search |
| MAIL-4 | Partial | Sanitizer/host policy/CSP, native webview, plain fallback/toggle, remote block/load once/sender permission, link confirmation | SEC-6 real corpus and normal-window lifecycle; later-OS native acceptance |
| MAIL-5 | Implemented | Reply/reply-all/forward, archive/delete/move/flag/read-unread/junk, account-owned queued/bulk operations | Broader provider special-folder/failure acceptance; no automatic expunge |
| MAIL-6 | Partial | Separate compose window, originating account retained, To/Cc/Bcc, local recipient suggestions, subject/body/attachments/signature, local/server draft revisions, encrypted drafts to self/local-only fallback, reopen/discard | Visible From/account presentation/selection policy, richer recipient UX and production Drafts interoperability; contacts sync is not available |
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
| CON-1 | Not built | Contacts navigation intentionally disabled | Alphabetical list, search and detail UI |
| CON-2 | Partial | Initial schema/contact-address storage foundations | Complete persisted/editable fields, photos, social/messaging handles and UI; no in-app messaging |
| CON-3 | Not built | Mail/attachment query foundations | Contact detail sections and contact-filtered attachment navigation/counts |
| CON-4 | Partial | Account-owned local contact/seen-address suggestions and selection in compose | Full contact-management integration and recipient-completion UX |
| CON-5 | Not built | Controlled CardDAV spike/interfaces | Production CardDAV/Graph sync and vCard import/export flows |

Production `App.Dav` and `App.Graph` contain project shells, not implemented account providers. `spikes/App.DavSpike` is interoperability evidence, not application sync. Calendar source is currently `CalendarDocumentCodec`, not a usable calendar workspace.

### 7.3 Attachments, interaction and localization

| ID | Status | Completed | Missing / acceptance still required |
|---|---|---|---|
| ATT-1 | Partial | File-first occurrence list/cards, type/document indication, sender/subject metadata and Go to email | Received-date presentation and consistent human-readable size/type metadata across views |
| ATT-2 | Partial | List, grid and sender grouping with selected-view styling | Sender avatar/name/count presentation; grouping/count completeness across pages |
| ATT-3 | Implemented | Direction/type/sender/date/size filters, combined query, sort and counts | PERF-1 scale/query tuning and native layout acceptance |
| ATT-4 | Implemented | Case-insensitive filename substring search | PERF-1 large-data acceptance; file-content search remains deferred |
| ATT-5 | Partial | PNG/JPEG preview, explicit Save/Open and Go to email with sender/subject context | Complete received-date/details presentation and native preview/selection acceptance; PDF preview post-launch |
| ATT-6 | Implemented | One row per occurrence, content-hash deduplication, references/cleanup and account ownership | Large cached-byte, concurrency and removal/retention acceptance |
| ATT-7 | Partial | Explicit confirmed temporary Open, filename sanitation and no automatic execution | Generic warning is the current baseline; SEC-1 origin/trust handling and category restrictions are not built; no integrated malware verdict |
| ATT-8 | Implemented | Background bounded PNG/JPEG thumbnails cached in SQLite, first frame/metadata stripping | SEC-3 process restrictions/hard timeout and SEC-5 expanded hostile corpus; no PDF or other-codec preview |
| KEY-1 | Partial | Named command infrastructure, Tab paths, command/help windows and headless action tests | Full first-run help, screen-reader/focus coverage and target keymap actions (including export/next-unread/expunge where in scope) |
| KEY-2 | Partial | Alpine-inspired context defaults and generated help | Full target map in UX spec is not all implemented; document/validate each remaining action before binding |
| KEY-3 | Implemented | Editable JSON keymap, normalized conflict/unknown-command checks and safe fallback retaining invalid overrides | Broader native key combinations/platform acceptance |
| KEY-4 | Implemented | Text editing preserves standard shortcuts; safe compose send alternative | Native editor/IME/scaling acceptance |
| KEY-5 | Implemented | Searchable command bar lists named commands and unavailable state | Native accessibility/focus acceptance |
| I18N-1 | Implemented | OS language default, persisted picker and runtime switch | Human language and full-screen native acceptance |
| I18N-2 | Implemented | Resource-based labels/fallback and satellite discovery without code changes; 269-key neutral es/fr/sw drafts | Assign human reviewers and sign off all launch translations; fixture languages are not supported complete translations |
| I18N-3 | Partial | SmartFormat plurals, culture propagation, RTL FlowDirection and tests | Audit all date/size/number/sort displays; several attachment values remain raw, not final localized presentation |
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
| UX-4 | Partial | Minimum-size navigation/divider tests, 800×600 sticky compose-footer test and Windows synthetic visual checks | All screens/states in both themes, translations, high contrast/scaling and screen-reader acceptance |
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

Current local evidence: Release build, audited restore, whitespace checks and redacted Gitleaks history/worktree scans pass; **186 tests pass and one Linux-specific test is skipped on Windows** (Core 11, Data 9, Sync 4, Integration 111 passed/1 skipped, UI 51). These counts are revision-specific local evidence, not fresh remote CI. Non-security analyzer warnings remain. See [redesign execution](ui-redesign-execution-2026-10-30.md), [mail/native/performance execution](remaining-work-execution-2026-10-30.md), [quality policy](code-quality-and-security.md) and [security/query assessment](ui-index-and-attachment-security-review-2026-10-30.md).

Owner-deferred/outside current delivery: Linux Radicale investigation, embedded PDF preview/S7, additional preview codecs, smartcards/hardware tokens, unified inbox, threaded grouping unless cheap, per-account post-server-deletion retention setting, distribution/signing/auto-update, mobile/touch heads, rich compose editing, Google Calendar/People APIs, PGP, attachment-content search, contact merge/deduplication, messaging/channel detection and protocol counter-proposals. Telemetry/built-in AI/web-client/server-product features are non-goals, not an approved future backlog. The real-newsletter corpus and Google client registration are explicitly unavailable/pending; controlled tests continue.

## 8. Concrete next deliveries

This is the single ordered work queue; roadmap milestones explain dependencies rather than maintaining another queue.

1. **Close the implemented-UI gaps and acceptance pass** (UX-4, MAIL-1/6, ATT-1/2/5, I18N-3, KEY-1/2): review current light/dark screens; display unread badges, From/account identity, attachment dates/friendly metadata and sender-group counts/avatar semantics. Exercise 1024×768, expanded locales and keyboard/screen-reader paths; finish state/focus fixes. Keep deeper pages/counts honest. Do not enable Calendar/Contacts prematurely.
2. **Harden attachment handoff** (SEC-1/5, ATT-7): define centralized policy, add Windows trust/origin adapter and localized failure/blocked states, test temporary and saved destinations and prove blocked paths never launch. Preserve no automatic extraction/execution.
3. **Tune measured database paths** (PERF-1): reproduce exact queries with the app's SQLite runtime, multi-account/skewed fixtures and concurrent writes; record before/after plans/timings, add the minimal forward migration, align sender collation, remove empty-search work, then improve count/paging behavior. Verify ownership and upgrade rollback/recovery invariants.
4. **Finish mail reliability/certificate gaps** (ACC-4/5, MAIL-6/7/9): add account removal confirmation/cancellation, QRESYNC state/deltas and fallback, current-trust revalidation and certificate lifecycle/error UX; extend controlled Drafts/SMTP tests. Real Google testing waits for registration and real mailbox testing for an authorized disposable account.
5. **Run scanner/decoder hardening slices** (SEC-2/3/5): choose the local scanner with written evidence, implement truthful scan states, then constrained image worker/timeouts and hostile fixtures. Keep PDF behind deferred S7.
6. **Deliver the first usable local Calendar slice** (CAL-1/2/3/4): persistence/repositories and migrations, local create/edit/delete and date/zone model, then day/week/month navigation, recurrence exceptions and import/export. Evaluate hostile recurrence/custom zones before normal untrusted sync. Only then enable Calendar navigation.
7. **Build invites, production DAV and Contacts, then Graph** (INV-1–5, ACC-2, CON-1–5, remaining CAL-4/ACC-1): invite response/conflicts/reminders, authenticated DAV discovery/deltas/persistence, Contacts/vCard/contact-linked mail/files, and Graph/MSAL mail/calendar/contacts/free-busy. Preserve roadmap dependencies and independent interoperability evidence.
8. **Close release gates continuously and on the final candidate** (REL-1, SEC-6, UX-4, I18N, NFR-1–5, QUAL-1): fresh active CI; owner-approved newsletter/lifecycle corpus when available; language reviewer sign-off; cold startup/scrolling/whole-process memory and large-byte tests; native accessibility and platform acceptance. macOS/Linux native gates apply to their later releases. Do not treat local passing tests or the UI restyle as a v1 release approval.
