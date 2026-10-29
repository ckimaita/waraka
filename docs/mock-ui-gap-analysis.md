# Mock UI gap analysis

## Scope

The `mocks` folder contains eight 2560×1600 light-theme screen references and an HTML/PDF presentation:

- Mail
- Compose
- Meeting invite
- Calendar
- Contacts
- Attachments: list
- Attachments: grid
- Attachments: by sender

The images are intent-level references, not pixel specifications. The existing UX document remains authoritative for keyboard, localization, accessibility, privacy, and state requirements.

## Screen and component inventory

| Mock | Required UI components | Required contracts/services | Current status |
|---|---|---|---|
| Mail | App rail; folder pane; new-message action; labels; search; unread-first toggle; message index; reading pane; message toolbar; attachment card; quick reply; footer sync status | `IReadMailService`, `ReadMailViewModel`, `IMailProvider`, message/folder query services, renderer boundary, outbox/pending operations, command registry | Core read-mail contracts and a view model exist; no Avalonia shell/views, local query service integration, renderer host, toolbar commands, or account/folder UI |
| Compose | Separate window; From/To/Cc/Bcc chips; subject; plain-text/optional-HTML body; formatting/link/attachment/event actions; attachment chips; send/save/discard footer; draft-saved status | Secret store, account repository, outbox, draft model, SMTP sender, attachment/blob services, compose commands | Not implemented; compose editor spike/decision must precede production UI |
| Meeting invite | Invite card; title/time/location/attendees; conflict banner; accept/tentative/decline/propose-time actions; day timeline; availability states | Calendar/event models, `ICalendarProvider`, conflict policy, free/busy capability/status, invite/iTIP service, calendar query service | Calendar schema/provider abstraction exists only partially; no UI or invite service; free/busy is explicitly capability-dependent |
| Calendar | App rail; mini month; calendar list; new-event action; day/week/month tabs; colored event grid | Calendar repository/query service, event recurrence/time-zone service, `ICalendarProvider`, calendar commands | Schema/provider contracts exist; no UI, query service, recurrence pipeline, or commands |
| Contacts | Contact list/grouping; avatar; detail pane; edit; send email/schedule meeting; social handles; messaging status rows; recent messages; attachments | Contacts repository/query service, `IContactsProvider`, contact-to-mail/calendar actions, attachment/message queries | Schema/provider contracts exist; no UI or query/action services; messaging detection must remain display-only in v1 |
| Attachments: list | Filters/counts; type checkboxes; sender/date/size filters; search; group/sort; list/grid/by-sender toggle; preview; open/save; received-in link | Attachment repository/query service, blob store, message link service, safe file/open-with platform service | Attachment schema/blob store exist; no attachment query/filter/grouping service, UI, preview policy, or commands |
| Attachments: grid/by sender | Preview cards; sender groups; file counts; grouped file rows | Same attachment query service plus grouping/presentation models | Not implemented |

## Cross-screen shell requirements

The mocks and UX document imply a common shell that is currently missing:

- 64px dark app rail with Mail, Calendar, Contacts, Attachments, Settings, tooltips, focus states, and keyboard navigation.
- Main content host with screen-level navigation and a footer showing sync/account status.
- Light-theme design tokens already exist; component tokens are still needed for spacing, typography, focus, selected/hover/error/warning states, chips, badges, cards, and skeletons.
- Screen-level state templates for empty, loading skeleton, offline, sync error/action, partial data, permission/auth required, and long-content truncation/tooltips.
- Window sizing and responsive behavior for the 1280×800 reference layout and narrower panes; minimum widths and collapse rules are unspecified.
- Localization keys for every visible label, tooltip, status, action, error, and empty state.
- Focus-visible and automation semantics for rail items, list rows, toolbar buttons, filters, tabs, dialogs, and virtualized content.

## Mock-to-plan gaps

### Architecture and UI composition

1. `App.UI` has no Avalonia views, shell, navigation host, or screen view models beyond the read-mail view model.
2. `App.Desktop` has no Avalonia `Application`/window composition; DI registration alone does not display the mocked UI.
3. The architecture specifies an `IMessageRenderer` webview boundary, but only a sanitizer helper exists. The webview host, remote-content policy, CSP, link handling, and HTML/plain-text toggle remain open.
4. The current read-mail service does not use the durable repositories or FTS search and returns a local-search placeholder error.
5. The current IMAP provider uses a single inbox path for body fetches and does not carry folder context for flag/move operations; this is insufficient for the three-pane Mail screen.

### Data and provider contracts

1. Folder records need unread counts, stable local/server IDs, and synchronization status for the folder pane.
2. Message persistence needs a stable server identity uniqueness rule; the current message upsert path conflicts on local `id` rather than `(folder_id, server_id)`.
3. Body caching needs explicit remote-content policy and renderer state, not only raw/sanitized body strings.
4. Attachment queries need immutable projection models for list/grid/by-sender views, filters, sort/group options, and message navigation.
5. Account setup needs password and OAuth2 flows through `ISecretStore`, account validation, permission/auth-required states, and a user-visible error model.
6. Calendar, contacts, invite, compose, draft, SMTP, and attachment actions need contracts before their screens can be implemented.

### Interaction and keyboard

1. Stable command IDs exist only for a few read-mail actions; the full rail, index, reader, compose, calendar, contacts, and attachment keymaps are not registered.
2. The help overlay and command bar required by the UX document are missing.
3. Selection, focus, range selection, unread navigation, page movement, and context-sensitive single-key handling need UI interaction models.
4. The mocks do not specify keyboard focus order, screen-reader names, or behavior when panes collapse; these need explicit acceptance criteria.

### Accessibility and localization

1. Every mock label needs resource keys; visible English text must not be embedded in views or view models.
2. Tooltips, accessible names, focus-visible styling, contrast, keyboard-only operation, and reduced-motion behavior are not defined for the mock components.
3. Dates, times, counts, file sizes, and plural messages require localized formatters and NodaTime/culture-aware presentation models.
4. RTL mirroring and narrow-window behavior need headless coverage; the mock only shows a wide light-theme layout.

### Security and privacy

1. HTML rendering must enforce the selected sanitizer allow-list, no scripts/forms/external stylesheets, blocked remote images by default, strict CSP, and safe external-link handling.
2. Compose and account setup must never put secrets in SQLite, logs, view models, or serialized navigation state.
3. Attachment preview/open/save must use bounded extraction, safe file names, MIME/content validation, and platform open-with behavior.
4. Messaging-channel rows in Contacts must remain stored/displayed-only and must not imply live detection or chat integration.

## Recommended UI implementation sequence

After the current read-mail foundation, insert a dedicated UI-shell phase before completing the rest of M1:

1. Build the Avalonia application/window composition and shared shell: rail, footer status, navigation host, theme/component tokens, focus styles, and state templates.
2. Finish Mail as the first true UI vertical slice: folder pane, index, reader, search, message actions, renderer host, account setup, and IMAP/local-store integration.
3. Add Compose as a separate-window slice after the compose editor spike, with drafts/outbox and secret-store/SMTP boundaries.
4. Add Attachments list/grid/by-sender views using a shared query/filter/group/sort model and safe preview/open/save service.
5. Add Calendar and Meeting invite together so event, conflict, free/busy, and invite actions share the same model.
6. Add Contacts and cross-links to Mail, Calendar, and Attachments; preserve display-only messaging channels.
7. Complete cross-screen keyboard command registration, help overlay, command bar, localization, accessibility, narrow-window behavior, and headless state coverage.

## Decisions needed before implementation

- Confirm whether the mock's 1280×800 layout is the minimum supported desktop size and define collapse behavior below it.
- Confirm which rail destinations are in the first shippable UI: Mail only for M1, or visible disabled/deferred Calendar/Contacts/Attachments entries.
- Confirm whether the Mail reader's quick reply is part of M1 or deferred to M2 compose.
- Confirm whether attachment preview is inline-only for M3 or may launch a platform viewer.
- Confirm the exact HTML renderer/WebView and secret-store adapters after the recorded spikes; do not treat the current sanitizer or in-memory secret store as production-ready.
- Confirm whether server-side search is optional fallback-only or required when the provider advertises `ServerSideSearch`.
- Confirm whether threading is excluded from the first Mail implementation, consistent with the existing deferred decision.
