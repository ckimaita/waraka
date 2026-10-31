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

The top application bar replaces the side rail for implemented views. Appearance offers Follow system, Light and Dark, persisted as `ui.theme`. Settings exposes the same options. Keyboard users can Tab to the menu and use normal menu keys, or invoke theme.system/theme.light/theme.dark/theme.cycle through the command bar. No existing key bindings are reassigned. Main-window minimum remains 1024×768; mail splitters remain keyboard adjustable.

Current tokens: light app #F1F5F9 / surface #FFFFFF / text #172033 / muted #526078 / border #DCE3EE / accent #4F46E5; dark app #0B1120 / surface #111B2E / text #E8EDF7 / muted #A6B3C8 / border #334155 / accent text #A5B4FC (Fluent action accent #818CF8). Controls use eight-pixel corners, cards twelve. Use semantic resources throughout supporting workflows. Authored HTML mail retains its colors; plain text and surrounding chrome follow the theme. Native title bars remain platform-owned.

Mail keeps Reply/Forward/Reply all visible; More actions contains the remaining reader commands and move destination. Privacy notices and S/MIME status remain visible. Attachments retains list/grid/by-sender, filters, metadata, preview and all Save/Open/Go-to-email actions. Calendar/Contacts navigation stays disabled until implemented. Supporting compose/settings/account/command/dialog surfaces share the same application theme.
