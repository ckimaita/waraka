# 02. Architecture

Decision statuses are in `03-tech-decisions.md`. This file describes the target structure and behavior, not implementation completion. Current status and source-validation limits are in `implementation-and-progress-tracker.md` and `code-audit-2026-10-29.md`. Product identity is Waraka; Mailtree remains in historical solution/namespace references.

## 1. Solution layout (DEFAULT)
```
src/
  App.Desktop/     Avalonia head: Program.cs, app lifetime, platform bootstrap
  App.UI/          Views, view models, styles, localization binding, command registry, keymap
  App.Core/        Domain models and interfaces. No UI, no I/O, no third-party deps except NodaTime
  App.Data/        SQLite access, migrations, repositories, FTS queries
  App.Sync/        Sync engine, outbox, scheduler, BusyBee job wiring
  App.Mail/        IMAP/SMTP provider (MailKit), MIME parsing, S/MIME, HTML sanitizing
  App.Graph/       Microsoft Graph provider (mail, calendar, contacts)
  App.Dav/         CalDAV and CardDAV client
  App.Calendar/    iCal.NET integration, recurrence, iTIP, free/busy
  App.Imaging/     Magick.NET thumbnails and previews
  App.Platform/    Secret store, notifications, open-with, file locations; per-OS code
tests/
  App.*.Tests/     Unit tests per project
  App.UI.HeadlessTests/
  App.IntegrationTests/   Local IMAP and CalDAV test servers
docs/  adr/
```
Dependency rule: `Core` depends on nothing; `UI` depends on `Core` and abstractions only; providers and data depend on `Core`. The host (`Desktop`) wires everything through DI.

## 2. Provider abstraction
Providers hide protocol differences and expose capabilities so the UI can degrade honestly.

```
IAccountProvider      Authenticate, TestConnection, Capabilities
IMailProvider         ListFolders, FetchHeaders(range or delta), FetchBody/Parts, SetFlags, Move, Append, Send
ICalendarProvider     ListCalendars, Delta(sync token), Put/Delete event, Respond(invite), FreeBusy(attendees, range)
IContactsProvider     ListBooks, Delta(sync token), Put/Delete contact
Capabilities flags    Idle, Qresync, FreeBusy, ServerSideSearch, Labels, ...
```
Implementations: `ImapMailProvider` + `SmtpSender` (MailKit), `GraphProvider` (all three interfaces), `DavProvider` (calendar + contacts). A Microsoft account uses Graph for all three; an IMAP account pairs IMAP/SMTP with an optional DAV provider.

### Account configuration discovery (ACC-6)

An account-discovery abstraction in Core returns immutable candidate settings and provenance, not an authenticated account. App.Mail owns provider-autoconfig XML retrieval/parsing, ISPDB lookup, and an injectable DNS/MX boundary; Desktop wires these services. The setup view model awaits discovery, displays editable candidates, and hands only the user's accepted configuration to account validation/authentication and persistence. Discovery does not access ISecretStore, create accounts, authenticate, or fetch arbitrary URLs embedded in XML. See ADR 0010 for precedence, network scope, bounded parsing, MX-domain validation, and fixture coverage. Any domain-template cache belongs in the existing SQLite store and excludes credentials and resolved per-user data.

The current implementation is described in ADR 0011. Discovery has no persistent cache. Gmail authorization is a separate explicit browser action with fixed endpoints, PKCE/state, a bounded loopback callback and OS-store-only renewable grants. Connection testing covers IMAP and SMTP without sending mail. Folder mirror policies inherit account defaults unless overridden. UI action services write local changes and durable server intent atomically. Attachment queries/transfer/preview use Core interfaces; image decoding runs in App.Imaging on background workers, and normalized thumbnails remain in SQLite.

## 3. Sync design
- **State per folder/collection** in `sync_state`: IMAP `UIDVALIDITY`, `UIDNEXT`, `HIGHESTMODSEQ`; Graph delta tokens; DAV sync-token or ctag/etag map. If `UIDVALIDITY` changes, resync that folder.
- **Initial sync** is windowed and newest-first so the UI is usable quickly; older mail backfills in the background within the configured window.
- **Incremental**: IMAP IDLE (one connection per account) with CONDSTORE/QRESYNC when offered, otherwise periodic polling; Graph delta queries; DAV sync-collection or etag diff.
- **Local mutations** (flag, move, delete, send, event edit) are applied optimistically and written to `pending_ops` / `outbox`. The sync engine replays them in order with retry and backoff. Conflict policy (DEFAULT): server wins for flags and folder placement, last-writer-wins by timestamp for calendar and contact edits, with a visible notice when a local edit was overwritten.
- **Bodies and attachments** are fetched on demand within the window and cached; the Attachments view lists what is known, with an indicator for items not yet downloaded.
- **Errors** are classified (auth, network, server, local); auth errors prompt re-login; others retry with backoff and surface in the account status.

## 4. Background work
BusyBee (in-memory) executes jobs; it does not persist or schedule (see T-10). Therefore:
1. A hosted `SyncScheduler` uses `PeriodicTimer` and provider push (IDLE) to enqueue jobs.
2. Durable intent (outbox, pending ops, sync cursors) lives in SQLite; on startup the scheduler re-enqueues anything unfinished.
3. Jobs are idempotent and keyed (for example `sync:{account}:{folder}`) so duplicates collapse.
4. Concurrency: bounded parallelism (DEFAULT 4); at most one sync job per folder; a per-account IMAP connection limit.
5. Each job gets a timeout; the failure handler classifies the error and schedules the retry.
6. Progress and state are published to the UI through an in-process event stream, not by polling the database.

## 5. Data access and threading
- One writer, many readers (SQLite WAL). All writes go through a single serialized writer queue; reads use separate connections.
- UI view models never touch the database directly; they use query services returning immutable models, with virtualized collections for lists.
- Search uses FTS5 external-content tables kept in sync by triggers or the writer.
- Migrations run at startup before any UI is shown; a backup copy of the file is made before a destructive migration.

## 6. Time handling (NodaTime rules)
- Store instants as UTC (`Instant`, as integer milliseconds or ISO-8601) and, for events and anything user-meaningful, the **IANA zone id** alongside (`ZonedDateTime` semantics).
- All-day events use `LocalDate`, not instants.
- Recurrence is expanded in the event's own zone so DST transitions behave correctly; expansion results are cached for the visible range.
- iCal.NET types are converted to NodaTime in `App.Calendar` only; the rest of the app never sees them.
- Windows zone names are mapped to IANA on import.
- The `IClock` abstraction (NodaTime) is injected everywhere so tests control time.

## 7. UI architecture
- MVVM with compiled bindings; one view model per screen and per major component.
- **Command registry**: every action has a stable id (`mail.reply`, `index.next`, `att.view.grid`); menus, buttons and the keymap all bind to ids. Keymaps are loaded from JSON per context (main, index, reader, compose, calendar, contacts, attachments).
- **Localization**: a markup extension `{loc:T Key}` plus a service; language switch updates bindings live.
- **Theming**: Fluent theme, tokens in a resource dictionary (see `05-ux-and-keyboard.md`), light first; dark theme is a later milestone but all colors come from tokens.
- **Webview host**: `IMessageRenderer` wraps the chosen webview control; the sanitized HTML is passed in, remote content policy and link handling are enforced by the host, not by the page.
- **Windows**: main window plus separate compose windows; the invite and attachment previews live in the main window.

## 8. Mail rendering and safety pipeline
1. Parse MIME (MimeKit). Choose the best part (HTML, else text).
2. Sanitize HTML (allow-list of tags/attributes/CSS), rewrite `cid:` images to local blobs, strip scripts, forms, and external stylesheets.
3. Block remote images and tracking pixels unless the user allows them for this message or sender.
4. Render with strict CSP and no JavaScript.
5. Links: show the real target, open in the system browser, warn on mismatched display text.

## 9. Configuration and paths
- Settings split into **app settings** (JSON in the OS config dir) and **user data** (the SQLite file). Credentials only in the OS secret store.
- The data file location is configurable; default per OS (`%AppData%`, `~/Library/Application Support`, `$XDG_DATA_HOME`).
- Logs in the OS log/cache directory with rolling files and a size cap.

## 10. Error and observability
- Typed errors from providers (`AuthRequired`, `Offline`, `RateLimited`, `ServerError`, `Conflict`) mapped to user-facing, localized messages.
- BusyBee's OpenTelemetry hooks may be used for local diagnostics but no telemetry is sent anywhere.

### Attachment handoff boundary

[ADR 0019](adr/0019-windows-attachment-handoff-boundary.md) wires Core policy/contracts, Platform private staging/native worker coordination, Desktop isolated STA worker entry and localized UI confirmation/launcher callbacks. Save/Open never bypass this service. Windows origin/policy validation runs in a killable child process; final bytes/account state are rechecked before handoff. No schema or dependency change. Successful-copy lifecycle, Office package inspection and later-OS native adapters remain open under S8/#20.

## Ready-work implementation update — 2026-11-01

See [execution evidence](ready-work-execution-2026-11-01.md) and [ADR 0021](adr/0021-ready-mail-and-attachment-boundaries.md) for current boundaries, implementation and remaining acceptance. This supersedes earlier statements that Office inspection, owned startup cleanup, printing, provider labels or CONDSTORE/QRESYNC were wholly unimplemented. Windows image isolation is a spike, not production preview integration. Native printer/keyboard, compose IME/accessibility, destination-handler and later-OS gates remain open; real newsletters remain owner-pending. No new dependencies are introduced.


## Library presentation boundary

App.Mail performs bounded extraction after a message body is stored. App.Data owns schema-10 extraction rows and source/account retention. The UI calls a Core ILibraryService through the active-account scope; it never queries SQLite or triggers provider downloads directly. Preserve the existing AttachmentsViewModel, preview and checked handoff as the Library Files tab. Links, Codes & bookings and Receipts use typed item rows with explicit source navigation and per-kind actions. Extraction payloads remain untrusted text; never render extracted HTML or automatically navigate to a URL.
