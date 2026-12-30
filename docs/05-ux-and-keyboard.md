# 05. UX, keyboard and i18n

Mocks: https://claude.ai/artifact/CUZtCWHru8NnksHseFKEQ9 (light theme, 1280x800 desktop). They show intent and hierarchy; they are not pixel specs.

## 1. Design tokens (from the mocks)
| Token | Value | Use |
|---|---|---|
| `bg.app` | `#F5F6F8` | app background, input fill |
| `bg.surface` | `#FFFFFF` | panes |
| `bg.rail` | `#17202B` | left app rail |
| `accent` | `#1D5FD1` | primary buttons, active rail item |
| `accent.soft` | `#E6EEFB` / `#DCE7FA` | selected row / chips / avatar fill |
| `accent.text` | `#17479E` | text on soft accent |
| `text` / `text.muted` | `#1B2430` / `#5B6674` | body / secondary |
| `border` | `#DDE2E8` (rows `#EEF1F4`) | dividers |
| `warn.bg` / `warn.text` | `#FCE3CF` / `#7A3A0A` | conflicts, second calendar color |
Type: system UI font (mocks used IBM Plex Sans as a stand-in); 14 px body, 18-24 px headings. Radius 6-8 px. Avatar circles 36 px with initials. All colors use semantic tokens. The owner now requests light and dark themes (implementation pending), superseding the earlier dark-theme deferral.

## 2. Global layout

**Supported minimum (DECIDED, ADR 0012):** 1024×768 logical pixels for the main window in the first Windows release. Smaller layouts are best effort. Verify scaling, keyboard access and core workflows at this minimum.

Left **app rail** (64 px, dark): Mail, Calendar, Contacts, Attachments, spacer, Settings. Content to the right, per screen below. Status and sync indicator in the window footer. Rail items have tooltips and keyboard access.

## 3. Screens (mock names in quotes)
1. **"Mail"**: three panes: folders + "New message" + labels (220 px); message index with search, unread-first toggle, avatar, sender, time, subject, snippet (360 px); reading pane with toolbar (Reply, Reply all, Forward | Archive, Delete), subject, header, body, attachment card, quick-reply field.
2. **"Compose"**: separate window: From, To/Cc/Bcc chips, Subject, formatting toolbar (Link, Attach file, Insert event; bold/italic if rich text is chosen, see MAIL-8), body, attachment chips, footer with Send, Save draft, Discard, draft-saved time.
3. **"Meeting invite"**: reading pane shows invite card: title, When/Where/Who, conflict banner, **Accept / Tentative / Decline / Propose new time**; right panel "Your <day>" mini timeline showing the invite as a dashed block against existing events, attendee availability (Free/Busy/Unknown) and "everyone free" suggestion when data exists.
4. **"Calendar"**: mini month + calendars list + "New event"; Day/Week/Month tabs; week grid with colored event blocks.
5. **"Contacts"**: list with initials avatars, group letters and a subtitle line that names channels (for example "Product · WhatsApp, Telegram"); detail with name, title, Edit, **Send email / Schedule meeting**, basic fields, **Social** (Instagram, Facebook, TikTok, X, LinkedIn, Add handle), **Messaging** (SMS, WhatsApp, Telegram, Signal rows with status text and action), then **Recent messages** and **Attachments** side by side ("View all N").
6. **"Attachments: list"**: left filters (All files with count, Received, Sent, **File type** checkboxes, Filter by Sender/Date/Size); toolbar with search, **Group**, sort, List/Grid toggle; rows lead with type badge, bold filename, size and type, then sender, subject, date; **Open email** button per row; preview pane (preview, Open, Save as, "Received in" with Go to email).
7. **"Attachments: grid"**: 4-column cards with preview tile, filename, size, subject, sender and date.
8. **"Attachments: by sender"**: sender group headers (avatar, name, file count) with file rows beneath.

Messaging-channel rows in Contacts are **stored and displayed only** in v1 (detection and chat are DEFERRED); use "Unknown"/"Confirmed by you" without implying live lookup. The mock's Message/Open chat/Invite buttons and channel history are outside v1 scope. Attachment search is filename-only despite mock wording about contents. Compose is plain text with optional HTML (ADR 0005/0008); bold/italic controls are not required. Attendee availability and shared free-time suggestions require provider data; otherwise show "Unknown".

### Account setup (ACC-6; not shown in the eight mocks)

Start with an email-address field, automatic setup action and visible manual setup option. Explain that automatic setup queries provider configuration and sends only the domain to Thunderbird ISPDB; address placeholders are resolved locally. Show cancellable progress without blocking navigation. Display the configuration source and editable incoming/outgoing servers, ports, TLS, authentication and usernames before the user accepts settings and tests the connection. Route M365 to the existing Graph flow.

No match, offline discovery, unsupported settings and validation failures provide an actionable manual path preserving entered values. A discovery result alone never saves an account or starts authentication. Labels, errors and accessibility names use localization keys. Tab/Shift+Tab reach fields/actions; focused buttons use standard Enter/Space activation. Escape cancels discovery outside a text editor; the visible Cancel button remains available while editing. Named commands include `account.discover`, `account.manual`, `account.test`, `account.save`, `account.cancel`, `account.select`, `account.policy`, `account.folderpolicy`, `account.signin` and `account.reconnect`. Gmail sign-in requires a registered development client and user browser interaction; it does not accept pasted tokens. M365 identifies the planned Graph path. See [ADR 0010](adr/0010-mail-account-autoconfiguration.md) and [ADR 0011](adr/0011-mail-setup-and-attachments-implementation.md).

## 4. States every screen needs
Empty, loading (skeleton, no spinners that block), offline, sync error with action, partial data (body or attachment not downloaded), permission/auth needed, and very long content (truncation with tooltip). Add these to the Headless tests.

## 5. Keyboard model
Alpine-inspired: **single-key, context-sensitive**, discoverable with `?`. Keymaps are JSON data per context (KEY-3). Text inputs keep OS shortcuts (KEY-4). The baseline below borrows Alpine conventions and adds keys for calendar, contacts and attachments; **the owner approved keys marked P** (Q8, ADR 0008). P is retained as the historical proposal marker.

### Main menu context (rail-level)
| Key | Command |
|---|---|
| `I` | Message index (inbox) |
| `L` | Folder list |
| `C` | Compose |
| `A` | Contacts (address book) |
| `K` P | Calendar |
| `F` P | Attachments (Files) |
| `S` | Settings |
| `?` | Help / key list |
| `Q` | Quit (confirm) |
| `Ctrl+K` P | Command bar |

### Message index
| Key | Command | Key | Command |
|---|---|---|---|
| `N` / `Down` | Next message | `P` / `Up` | Previous message |
| `Enter` / `V` | Open message | `D` | Delete (mark/move to Trash) |
| `U` | Undelete | `R` | Reply (`Shift+R` reply all) |
| `F` | Forward | `S` | Save / move to folder |
| `E` | Export message | `W` | Where is (search) |
| `J` | Jump to message/folder | `;` | Select by criteria |
| `:` | Select current | `A` | Apply command to selection |
| `Tab` | Next unread | `X` | Expunge / empty deleted |
| `-` / `Space` | Page up / down | `<` | Back |

### Reader and compose
Reader target map: `N`/`P` next/prev message, `Space` page down, `-` page up, `R`, `F`, `D`, `<` back to index, `T` take address into contacts, `H` P toggle HTML/plain text. Compose target: `Ctrl+X` send outside text editing, `Ctrl+C` cancel/discard outside text editing (confirm), `Ctrl+O` P postpone/save draft, `Ctrl+T` P address picker, `Tab` field next. `Ctrl+Enter` provides send inside text editors; ordinary cut/copy remain available (ADR 0011). Current implemented bindings are listed below; this target map is not a claim that every action exists.

### Calendar P
`D`/`W`/`M` day/week/month, `T` today, `N`/`P` next/previous period, arrow keys move between events, `Enter` open event, `C` new event, `Esc` back. Invite card: `A` Accept, `T` Tentative, `D` Decline (confirm).

### Contacts P
`N`/`P` next/prev, `Enter` open, `C` new contact, `E` edit, `M` compose to contact, `W` search, `F` attachments for this contact.

### Attachments P
`N`/`P` move, `Enter` open file, `O` open email, `S` save as, `V` list/grid/by-sender cycle, `W` search, `T` toggle type filters panel, `Tab` next group.

Rules: every command has a stable id; no key may be bound twice in one context (report conflicts); the help overlay is generated from the active keymap; all commands appear in the command bar.

## 6. Internationalization
- `.resx` source `en-US`; keys are stable, descriptive (`mail.reply.button`), never English text.
- Launch languages: en-US plus neutral es, fr and sw, using Git-reviewed .resx files and human language review before launch (ADR 0012).
- Runtime language switch re-renders without restart; fallback chain: selected culture, neutral culture, en-US.
- Plurals through a plural-capable formatter (ADR in M0); never concatenate sentences.
- Dates/times formatted from NodaTime with culture patterns; first day of week and 12/24h follow the OS unless overridden.
- RTL: `FlowDirection` mirrored; icons with direction are mirrored; test with Arabic or Hebrew.
- Pseudo-locale (expanded, accented) in CI to catch truncation and hard-coded strings.
- Layouts allow 40 percent text expansion; no fixed-width labels.

## 7. Accessibility
Automation names and roles on every control; logical focus order; visible focus ring; contrast AA; status never conveyed by color alone (mocks use text for Free/Busy and channel status); respects OS text scaling and reduced motion.

## Current foundation keyboard paths

The shipped JSON is `src/App.UI/Commands/default-keymap.json`. At startup it is copied to app-data `keymap.json` when absent; edit that JSON to override bindings and restart. Gestures and command IDs are validated, and normalized conflicts are checked across repeated context sections. Invalid/unreadable overrides retain their file and activate defaults. Current handlers cover Mail/Attachments/Settings navigation, account setup and mirror settings, compose, message next/previous/back/search, durable single/bulk mail actions, reply/reply-all/forward, plain-text toggle, attachment views/filter/preview/open/save/email navigation, draft save and the command bar. Complete v1 keymap/action coverage remains tracked.

`Ctrl+K` opens the command list with key hints; `?` opens it outside text editing. `S` opens Settings, `I` Mail and `F` Attachments at rail level. In the message index, `R` replies, `Shift+R` replies to all, `D` queues Trash and `U` queues unread. Mail list multi-selection uses standard platform selection gestures; action buttons apply to the selection. Attachments context uses `L` list, `G` grid, `B` sender grouping and Enter Go to email. All actions are also reachable through buttons and the command bar.

Text inputs retain ordinary editing keys. Compose uses `Ctrl+Enter` send, `Ctrl+X` send outside text inputs and `Ctrl+O` save draft; Undo/Discard are named commands. Compose opens separately, retains its originating account, saves on close and refuses to close if saving fails. Discard requires confirmation. Settings exposes account selection/setup, inherited mirror policies, Google reconnect, language, storage usage/integrity/compaction and outgoing-message recovery. Native mail links show their target before browser launch. First run without accounts opens Settings. A standalone local renderer probe is available with `--renderer-smoke true --data-directory <isolated-directory>`; it is not the normal first-run flow.

Attachments show at most 100 occurrences per page. Filename/type leads, message context is secondary. Search is filename-only; date filters use explicit UTC ISO dates, and unknown remote sizes remain unknown until download. Selection does not automatically download a remote file. Explicit PNG/JPEG preview may download it; cached raster thumbnails load locally. Save sanitizes the suggested name. Open asks for confirmation and materializes a temporary copy. Embedded PDF preview is deferred beyond the first Windows release; explicit safe external opening covers PDFs initially. The supported main-window minimum is 1024×768 logical pixels (ADR 0012); layout and resource-limit validation remain outstanding. PNG/JPEG-only previews are accepted for this release; other formats use explicit Save/Open.

Current Mail panes collapse folders below 900px and use one list/reader pane below 650px; Escape returns to the index. These implementation breakpoints require final UX acceptance. Runtime resource fixtures include Arabic, Japanese, Russian plural samples, and the test pseudo-locale; they are not completed launch translations.

## Mail completion controls (ADR 0014)

Mail exposes sort by date/sender/subject/size, unread-first and combined sender/UTC-date/attachment filters through `mail.filters.apply`. The through-date includes that entire UTC day. Search is folder-scoped when a folder is selected. Load more is in the message pane and retains the applied query. The default mirror window is 90 days; choosing headers-only for a folder lists all its headers and fetches bodies when opened. Saved scope changes request a rescan. Inbox is included even when a server namespace lists only its descendants.

Compose command-bar actions include `compose.attach`, `compose.attachment.remove`, `compose.recipient.apply`, `compose.signature.save` and `compose.signature.insert`. Attachments are bounded to 20 files/25 MiB combined and persist with local drafts. Recipient suggestions cover account-owned contacts and cached senders for the most recently edited To/Cc/Bcc field; selection is explicit. Signatures are saved per originating account and inserted explicitly. These new labels still require launch-language review.

## Applied Fluent presentation

The desktop now explicitly selects the light variant and loads shared `WarakaTheme` styles over Avalonia Fluent. Fluent's accent palette follows `AccentColor`; primary New message, Send and Save account actions use its accent class. Shared control styles use 14px window text, six-pixel corners, 32px minimum input/button heights and consistent button padding. Native Fluent templates retain focus, hover, disabled and keyboard behavior. Headless shell tests load the same shared theme. This describes the current light-only implementation. Light/dark themes are now requested; native visual, scaling and screen-reader acceptance is still required.

## Adjustable mail panes

Drag either six-pixel divider to resize Mailboxes ↔ message headers and message headers ↔ reading pane. Tab can focus a divider; Left/Right changes its position in 16-pixel increments. The command bar exposes `mail.layout.mailboxes`, `mail.layout.headers` and `mail.layout.reset`. Minimum pane widths keep neighboring content usable. Dividers hide with their panes in compact layouts; adjusted widths return when the wide layout returns. Widths are retained for the view lifetime, not yet persisted across restarts.

Compose includes a Windows-only S/MIME section: explicit Sign/Encrypt commands, personal certificate selection, refresh, and bounded `.p12`/`.pfx` import with a masked password. No certificate is selected silently. Import passwords/bundle buffers are cleared after use; certificate removal remains in the Windows certificate manager. Read trust labels describe the cached verification snapshot and distinguish untrusted, revocation-unknown, invalid and sender-mismatch states. Additional native accessibility and language review remains required.

Compose now offers a per-draft undo-send window (5/10/15/30/60 seconds; default 5). It survives reopening, and the send label reflects the selected delay. The backend accepts only 1–60 seconds and checks eligibility against the persisted deadline. Action buttons wrap for longer translations. Restoring a saved draft restores its originating account even if another account is currently selected.

Native HTML loading now requires the application-provided HTML document policy. Sanitization runs on a worker at the view boundary; absent policy, guard failure or oversized HTML keeps readable plain text. The synthetic native security probe is isolated and opt-in; its constant DOM diagnostics are not part of ordinary mail rendering.

Encrypted drafts autosave locally until a usable personal certificate is selected, with a localized local-only notice. Server drafts encrypt bodies and attachments to that certificate; headers remain visible. Replies and forwards of decrypted messages inherit encryption. Earlier server copies cannot be withdrawn by enabling protection. See ADR 0015 for the owner-approved policy.


## Updated visual direction (owner request, 2026-10-30)

Use `mocks/New-UI.html` as a guide to hierarchy and appearance while preserving current features. Implement both light and dark themes. The existing left rail is the current implementation; the proposed top navigation and theme/token work are detailed in the [UI/index/security assessment](ui-index-and-attachment-security-review-2026-10-30.md). Desktop scope and keyboard/accessibility requirements remain unchanged.


## Implemented appearance and navigation (ADR 0016)

The top application bar replaces the side rail for implemented views. Appearance is a sliding Light/Dark switch, persisted as `ui.theme`. Settings retains Follow system, Light and Dark. Keyboard users can Tab to the switch and press Space, or invoke theme.system/theme.light/theme.dark/theme.cycle through the command bar. No existing key bindings are reassigned. Main-window minimum remains 1024×768; mail splitters remain keyboard adjustable.

Current tokens: light app #F1F5F9 / surface #FFFFFF / text #172033 / muted #526078 / border #DCE3EE / accent #4F46E5; dark app #0B1120 / surface #111B2E / text #E8EDF7 / muted #A6B3C8 / border #334155 / accent text #A5B4FC (Fluent action accent #818CF8). Controls use eight-pixel corners, cards twelve. Use semantic resources throughout supporting workflows. Sanitized HTML messages follow the app surface, text and accent/link colors in both themes; sender styles remain stripped. Plain text and surrounding chrome follow the theme. Native title bars remain platform-owned.

Mail keeps Reply/Forward/Reply all visible; More actions contains the remaining reader commands and move destination. Privacy notices and S/MIME status remain visible. Attachments retains list/grid/by-sender, filters, metadata, preview and all Save/Open/Go-to-email actions. Calendar/Contacts navigation stays disabled until implemented. Supporting compose/settings/account/command/dialog surfaces share the same application theme.


## UI completeness follow-up (2026-10-31)

Folder rows show localized unread badges, suppress zero counts and expose descriptive automation names. Count refresh after actions retains the selected folder. Native folder-item Up/Down selection remains active.

Compose begins with a read-only From field showing its originating account name/address; it is focusable/copyable with ordinary editor shortcuts. Choose a different active account in Settings before creating a new message. Reopened drafts retain their own account even when global selection changes; unavailable accounts are explicit.

Attachment list/grid/group/detail metadata uses selected-culture binary size units, localized type names and NodaTime short dates/times with an explicit zone. Original MIME type remains available through the type tooltip. Unknown sizes/dates/senders are labeled honestly; sent items use a Sent date caption. Metadata refreshes on language changes without resetting selection. Sender groups show available header display name and address (address fallback), local initials and both page and full filtered sender counts; the name is not a trust claim. Existing cached rows without a name continue using their address until headers are refreshed. No contact-photo network lookup is introduced.

Tab/Shift+Tab reaches grouped file buttons; Enter/Space selects one for its detail actions. L/G/B switch attachment views; Enter in the attachment index retains the existing Go to email binding; the command bar exposes remaining named actions. Page range, loading/error/empty states and disabled previous/next states are visible and localized. A failed page fetch retains the previous displayed range. These updates do not implement unavailable target commands or claim formal screen-reader/high-contrast acceptance.

Folder/message list container names are localized user-facing labels (including folder unread totals), not diagnostic record strings. Culture changes refresh those names. See the [UI completeness execution record](ui-completeness-execution-2026-10-31.md) for evidence and release limits.

## Reader and attachment usability corrections (2026-10-31)

The attachment filter/results divider is draggable and keyboard focusable. Tab to it and use Left/Right in 16-pixel increments, or focus it using `att.layout.filters` in the command bar. Filter width is bounded at 160–400 logical pixels; results retain at least 240. Width lasts for the view lifetime.

Mail remains attached while another destination is visible, preserving the native browser controller. Go to email loads the target message before showing Mail, avoiding initialization with the previous message. Plain/HTML switches reuse the controller. This addresses the WebView2 asynchronous initialization-abort path observed in Windows crash events; it does not suppress unrelated dispatcher exceptions.

## Reader actions and sender card (2026-10-31)

Reply, Forward, Reply all, Archive, Delete and Star/Unstar are directly visible in a wrapping toolbar. Star state also appears in the message list. Existing `mail.action.flag` and `mail.action.unflag` remain available for explicit bulk operations; `mail.flag.toggle` chooses the opposite of the current message state and applies it to the selection. The selected message remains selected after a successful refresh when still present. Delete keeps the existing move-to-Trash behavior, without automatic expunge. Actions serialize while one is applying.

A themed sender card distinguishes sender display name, address and initials from the subject/body. Names come from message headers, not an assumed verified contact. Missing names fall back to the address for display; Copy name is disabled when there is no actual name. Copy email address is disabled without an address. Identity text is selectable. Tab to the Copy buttons or invoke `mail.sender.copyname` / `mail.sender.copyaddress` in the command bar. No new default shortcuts replace existing bindings.

The list displays server received time when known, otherwise a clearly labelled message date. The reader shows both fields, formatted via NodaTime in the system time zone and current language. Cached rows without receipt metadata say so until headers refresh. Sender Date is never labelled as received time.

MAIL-10 now follows the owner’s simplified scope: inline plain text, no draft/autosave or S/MIME handling. Full-window replies continue to use the existing protected-draft/outbox flow.

## Mail usability pass (owner follow-up)

The list uses a paperclip marker, unread dot and bold subject/sender, a bottom separator, and a small right-aligned date on the same row as the subject. Date tooltips retain the full localized timestamp and zone. Newest/oldest, largest/smallest, sender A–Z/Z–A and subject A–Z/Z–A all sort the query before pagination; dates use received time with message Date fallback.

Opening a message in the visible reader marks only that message read and refreshes the local count. A hidden reader cannot mark messages read. Mark unread keeps its state through body/image reloads, action refresh and sync; selecting/opening it again can mark it read. A failed read-state update preserves the loaded body and reports an action error. Existing explicit read/unread commands still support bulk selections.

Sender copy buttons are compact icons beside their fields, with localized tooltips/accessibility names. To and Cc display the known recipient lists as selectable text, including multiple recipients; missing/undisclosed/Bcc addresses are not invented. Sender metadata scrolls within a bounded header, preserving body space. Attachments show names and sizes in the reader and open `mail.attachments` scoped to that message/account. Entering that scope clears unrelated global filters and waits for any active attachment query; `att.message.clear` returns to all files.

The native browser fills the body viewport directly and handles its own scrolling; the plain-text fallback is a SelectableTextBlock in its own scroller. A timeout displays fallback without permanently forcing later messages into plain text. The required host guard rewrites external link hrefs to per-document opaque `about:blank` query targets. Only the host map resolves them to an allowed real URL for confirmation; links cannot speculatively fetch their real destinations inside the reader. Mail scripts remain blocked and CSS remains stripped. Explicit Load once/Always for sender continues to govern remote images.

`mail.refresh` is exposed by a Sync now button, queues the existing account sync and displays/locks while queued/running. It preserves selection on completion and retains the configured mirror policies; it does not force full-body downloads outside those policies.

`mail.quickreply` toggles a fixed-height inline editor; opening focuses it and closing retains per-message unsent text without sending or discarding; attachment details collapse to leave space. `mail.quickreply.send`, `.discard` and `.undo` are available by Tab or the command bar. Send/Discard/Undo stay visible at 1024×768. The recipient/subject/quote follow the selected message together. Each message retains its own unsent text in memory; switching back restores that text. Sending verifies selection again and is disabled while the selected body/quote is unavailable. An in-flight send keeps a captured target and updates only its own buffer. Sending uses the durable outbox and checks the active account. Failure retains text; Undo restores it when still eligible. The UI explicitly states plain text, no autosave, no encryption and the quoted original. Unsent text is in memory only until discard/app exit; quick reply does not change the separate full composer’s draft/S/MIME policy.

Plain-text messages/fallback retain selectable body text and expose bounded HTTP/HTTPS/mailto shortcuts underneath it (up to 64 candidate URLs from the first 256 KiB). They use the same `mail.link.open` command and real-URL confirmation as HTML links.

## Quick-reply selection and quoted context correction

An already-open editor now follows message/account identity rather than retaining the first recipient. Reply-To, subject, references and the quoted body all come from the same loaded message. Old/mismatched or failed body loads cannot enable Send. Quote formatting runs off the UI thread and stale formatting results cannot replace a newer selected quote. Empty abandoned buffers are removed; unsent text and each message's send/undo state stay separate in memory. No draft file or server draft is created.

The outgoing reply includes the original subject in a quoted header and the original body with `>` prefixes, below the authored reply. A read-only, scrollable quote preview sits below the editor; the `Re:` prefix is not duplicated. Encrypted/decrypted protected originals use the full Reply workflow to preserve the existing protection policy. The minimum-window, keyboard and no-autosave rules remain unchanged.

## Reader theme and quick-reply toggle

The Quick reply control is a real toggle with checked-state accessibility. The command bar uses the same `mail.quickreply` action. Closing keeps the current per-message buffer in memory, and Send/Undo are disabled while the editor is hidden. Reopening resolves the current selection again, so moving between messages while closed cannot reuse the previous recipient.

The HTML host binds trusted background/text/link colors to `BgSurfaceColor`, `TextColor` and `AccentColor`. Dark uses #111B2E / #E8EDF7 / #A5B4FC; light uses #FFFFFF / #172033 / #4F46E5. Native background, body colors, visited link color and the color-scheme metadata follow the effective app theme, including Follow system. Changing theme regenerates the guarded document on the retained native controller. Sender CSS remains stripped and CSP remains unchanged; opaque protected-link targets, explicit remote-image permission and selectable text remain in force.

### Checked attachment Save/Open

`att.open` and `att.save` remain available through attachment buttons and the command bar/custom keymap. The Windows flow now uses [ADR 0019](adr/0019-windows-attachment-handoff-boundary.md): blocked/unknown/active/archived types offer Save only; native rejection blocks both actions. Open requires verified origin protection and confirmation every time, including an explicit scanner-unavailable notice. Save warns for uncertain/active types, unavailable origin protection or a native prompt requirement. Cancel is the default button and Escape action; long warnings scroll while buttons remain visible. Changing selection cannot retarget the captured attachment, and account changes/view detach stop handoff. Successfully opened private temporary copies remain until Waraka closes, when cleanup is attempted; the confirmation explains that external use should finish first and locked files may remain. Crash/leftover recovery remains #19. Unverified Office packages remain Save-only. macOS/Linux Open is conservatively blocked until native protection is validated; Save warns about unavailable origin protection.

Owner decision (2026-10-31): remove opened temporary attachment copies when Waraka closes. Shutdown cancels/drains active handoffs, then attempts deletion only of this session’s tracked private staging directories, off the UI thread. Locked/inaccessible files are left intact without forcing external applications closed or weakening permissions. Saved files are not deleted. The Open warning explains that external use should finish before Waraka closes. Crashes/forced termination and leftover-copy recovery remain #19 acceptance limits. This supersedes the earlier indefinite-retention/cleanup-choice notes.

## Ready-work implementation update — 2026-11-01

See [execution evidence](ready-work-execution-2026-11-01.md) and [ADR 0021](adr/0021-ready-mail-and-attachment-boundaries.md) for current boundaries, implementation and remaining acceptance. This supersedes earlier statements that Office inspection, owned startup cleanup, printing, provider labels or CONDSTORE/QRESYNC were wholly unimplemented. Windows image isolation is a spike, not production preview integration. Native printer/keyboard, compose IME/accessibility, destination-handler and later-OS gates remain open; real newsletters remain owner-pending. No new dependencies are introduced.

Printing uses named command `mail.print` (Ctrl+P) and the reader toolbar. It captures the loaded message, headers and body in a separate light print preview; no remote images or attachment contents are fetched for printing. The native Print button requests system UI and does not claim printer success. Browser-focused shortcut routing remains a native acceptance gate. Provider labels are selectable metadata distinct from folders. Account settings show localized account-scoped running/outstanding-error state; error details are classified hints, never raw provider exceptions.

## Local workspace implementation — 2026-11-01

[ADR 0024](adr/0024-local-calendar-and-contact-workspaces.md): schema 6 marks intentionally local contacts without adopting historical unowned rows. Core-backed local contact CRUD/search and compose suggestions, and local Calendar persistence plus bounded appointment/agenda editor are implemented. Windows host navigation enables the actual local pages; Ctrl+Alt+C/ Ctrl+Alt+A and named commands provide keyboard access. Calendar grid/exception UI, reminders, ICS/vCard import/export and the required Library extraction remain incomplete. Launch-language additions need human review. Use the [finite Windows release checklist](windows-v1-release-checklist.md), not superseded broad acceptance campaigns.

## Calendar grid / Contacts transfer continuation — 2026-11-01

[ADR 0025](adr/0025-calendar-grids-and-local-vcard-transfer.md) and [execution evidence](calendar-contacts-execution-2026-11-01.md) record culture-aligned day-cell grids/navigation and bounded local vCard import/export. Existing UID/raw columns now round-trip, without a migration or new dependency. Native picker/locale acceptance remains; exception editing, reminders, ICS and #72 remain incomplete. Pushed baseline 721392d has successful Windows CI; subsequent local work is not covered by that remote run.

## Contacts-first batch and ATT-9

[ADR 0026](adr/0026-contacts-first-editing-and-attachment-scope.md) and [execution evidence](contacts-first-execution-2026-11-01.md) record the local card/editor workflow, per-address compose/copy, dirty-edit/close guards, search/limit feedback, and global role-scoped attachment exclusions with explicit message access preserved. No migration/dependency is added. Contacts activity remains next; Calendar follows Contacts and #72 remains required. These changes are local, with publication/native review still open.


Contacts origin badges and the origin filter distinguish automatic, manual, imported, synced and historical unknown contacts. Editing automatic contacts marks them reviewed without changing origin. The capture settings expander exposes Pause/Enable and explicit Save ignore rules through named commands `contacts.capture.pause`, `contacts.capture.enable`, `contacts.capture.rules`; reach all controls with Tab or the command bar. Ignore rules are exact localparts (case-insensitive, before plus tags), not substring filters. See ADR 0027.


Contact cards show up to ten local recent messages and five Files for the selected mail account, side by side. Source-email buttons and View all files are named commands `contacts.activity.message`, `contacts.activity.file`, `contacts.activity.files`, reachable with Tab/command bar. The latter resolves current contact addresses rather than pinning stale strings. Files exclude Sent/Drafts/Junk/Trash. Empty/no-account/loading/failure states disclose scope. See ADR 0028 for controlled and native review limits.


Calendar uses explicit New/Edit and read-only detail states. Ctrl+N creates, F2 edits the selected series, Ctrl+S saves, Ctrl+Shift+I imports ICS and Ctrl+Shift+E exports the selected saved calendar. Tab/command search reaches single-occurrence edit/cancel and edit cancel/discard/keep. Browsing is locked during editing; dirty cancel/window close asks before discard. Viewer and event zones are separate. Imported exception-set whole-series schedule edits are refused with guidance to individual occurrences; no silent reconstruction. See ADR 0029 for transfer/resource bounds and remaining reminder/native work.


Calendar reminder minutes are explicit (blank: none, zero: at start, maximum 10080 elapsed minutes). Unsupported imported alarms remain read-only/inert. The Reminders expander exposes Pause/Enable named commands `calendar.reminders.pause` / `calendar.reminders.enable` and up to 20 status records with issues first. Notifications contain only a generic localized count; open Calendar for details. “Requested” means sent to Windows, which may suppress display. Checks run while Waraka is open with 24-hour catch-up; uncertain interrupted requests do not automatically repeat. See ADR 0030.


## Library screen delivery requirements

Rename navigation to Library while retaining the current Files filter, resizable panes, previews, Save/Open protections, contact/message filters and keyboard actions. Add tabs Files, Links, Codes & bookings, and Receipts. Extraction items are primary rows; sender/date and Go to email are secondary. Links group by domain with source counts, newest source, explainable hidden-noise toggle, copy and protected explicit-open confirmation. Codes and bookings have separate categories; codes stay masked until reveal/copy. Reader summaries/chips must verify the selected message and account. Receipt details permit correction/review and show separate exact per-currency totals; CSV is an explicit filtered export. Add bookings to Calendar only after user review and link created events to their sources. Each action needs localized text, accessible names and named commands. Cover light/dark themes, keyboard navigation, empty/loading/limited/error states, account switching and dirty-edit guards. Representative-mail review and native accessibility remain release checks.


Contact detail history defaults to subject-thread groups with an expandable path to the exact message. Provide a per-contact flat-list switch and a clearly confirmed “Remove contact history” action that does not delete messages.
