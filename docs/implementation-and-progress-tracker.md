# Mailtree implementation and progress tracker

This document is the single source of truth for implementation status, roadmap sequencing, mock-driven UI gaps, technical constraints, and remaining decisions.

## Product and architecture baseline

Mailtree is a cross-platform, keyboard-first desktop email client for Windows, macOS, and Linux using C#/.NET 10 and Avalonia. It is local-first and privacy-focused, with planned IMAP/SMTP and Microsoft Graph mail, CalDAV/CardDAV calendar and contacts, a first-class attachments view, SQLite/FTS5 storage, strict localization, accessibility, security, and offline behavior.

The dependency direction is `App.Core` at the center and `App.Desktop` as the composition root. Durable work belongs in SQLite; BusyBee is an execution queue, not a durable work store. Requirement IDs should be used as the traceability unit for tests, pull requests, and acceptance criteria.

## Status legend

- `[x]` Complete or verified.
- `[~]` In progress or partially implemented.
- `[ ]` Planned or not implemented.
- `Decision needed` means an owner decision or technical spike is required before production implementation.

## Current project snapshot

### Completed or verified

- `[x]` `IMailProvider` contract defined in `App.Core`.
- `[x]` IMAP provider implemented in `App.Mail.Imap.MailKitImapProvider`.
- `[x]` `ReadMailService` implemented against `IMailProvider`.
- `[x]` Generic Host and dependency injection are wired in the desktop composition root.
- `[x]` `IAppClock` is registered.
- `[x]` Startup-safe provider registration prevents an IMAP connection before account configuration.
- `[x]` `IReadMailService` is registered.
- `[~]` Provider abstractions and sync scaffolding are present, including BusyBee wiring, scheduling, retries, progress, and provider error classification; the default sync handler and recovery scan are still placeholders.
- `[x]` Local store foundations and the initial SQLite schema are present.
- `[~]` Platform paths, logging, localization, command registration, secret-store abstractions, platform secret-store adapters, and capability checks are present; platform validation and production hardening remain.
- `[x]` CS7014 was resolved by removing `[STAThread]` from the top-level-statement `Program.cs`; the solution builds successfully.

### Current implementation focus

- `[~]` Avalonia shell and shared UI infrastructure: application/window composition, a 64px rail, a three-pane Mail view, an Attachments placeholder, disabled/deferred destinations, and responsive navigation are present.
- `[~]` Mail is the primary visible product surface. The folder pane, message index, reader, search, local repository integration, remote-image controls, and basic sanitized rendering path exist; account UI, sync-driven population, toolbar commands, full HTML rendering, and production state coverage remain.
- `[~]` Account persistence, account-scoped provider selection, and platform secret-store adapters exist; account setup UI, active-account UX, OAuth/SMTP flows, and production security validation remain.
- `[~]` Compose has a minimal in-shell editor and save-to-outbox behavior; the separate-window editor, send flow, drafts, attachments, localization, and production compose security remain.
- `[~]` Attachments has a placeholder view; Calendar, Contacts, and Meeting invites remain deferred milestones without visible shells.

The absence of full Contacts, Calendar, and Attachments shells is intentional at the current stage. Their contracts and UI gaps remain tracked below so they are not lost from the roadmap.

## Concrete next steps

Update this section as work is completed. Each item should be checked only when the implementation and its validation evidence exist; add the relevant test, ADR, or commit reference in the same change.

1. `[ ]` **Add startup and provider tests.** Verify that the desktop service graph resolves without an account, `MailProviderFactory` returns `UnavailableMailProvider` with no accounts, and an account produces an account-scoped IMAP provider.
2. `[ ]` **Implement real sync execution.** Replace `DefaultSyncJobHandler`'s start/complete stub with folder/header/body synchronization, durable cursor updates, retry/error mapping, and recovery work sourced from persisted state.
3. `[ ]` **Add account setup and active-account UI.** Connect `AccountService` to a localized Avalonia flow, validate configuration, select the active account, and expose authentication/provider errors without logging secrets.
4. `[ ]` **Complete the Mail data path.** Ensure synchronization populates local folders/messages, preserve folder context for provider operations, and add tests for offline, empty, partial, and cached-body behavior.
5. `[ ]` **Resolve the message-rendering spike.** Choose and record the production WebView/sanitization boundary, then replace the current text-only `MessageHtmlView` path with safe HTML/plain-text rendering and CSP/link/remote-content tests.
6. `[ ]` **Finish Mail interaction infrastructure.** Add localized rail labels and visible text, toolbar/search/read-state commands, keyboard focus behavior, loading/error/empty states, and headless UI coverage.
7. `[ ]` **Harden secret storage.** Validate Windows DPAPI, macOS Keychain, and Linux Secret Service behavior on supported environments; replace or formally approve the portable fallback before release.
8. `[ ]` **Advance Compose after its spike.** Decide the editor boundary, then move the current minimal form to the planned separate-window draft/outbox flow with SMTP and attachment contracts.
9. `[ ]` **Start deferred destination milestones only after Mail is stable.** Implement Attachments first, followed by Calendar/Meeting invites and Contacts, keeping disabled navigation until each destination has a functional vertical slice.

### Next-step update rules

- Keep the list ordered by the next meaningful dependency, not by the date it was added.
- Split an item when it grows beyond one independently testable vertical slice.
- Change `[ ]` to `[~]` when implementation has started, and to `[x]` only when the acceptance evidence is complete.
- Move completed detail into the relevant milestone while retaining a short completion note or evidence link here.

## Milestones and implementation sequence

### M0 — Foundations

- `[~]` Establish the .NET/Avalonia solution and project layout while preserving an explicit migration/retirement decision for the existing C++ scaffold.
- `[ ]` Verify and pin foundational dependency versions, supported OS/runtime identifiers, licenses, native assets, and advisories.
- `[ ]` Create required ADRs and `docs/licenses.md` after dependency verification.
- `[x]` Wire Generic Host, dependency injection, logging, platform paths, localization, command registration, and clock policy.
- `[~]` Establish provider contracts and sync infrastructure, including queue wiring, retries, progress, and error mapping; real synchronization and recovery remain.
- `[~]` Complete local-store migrations, repositories, query services, durable outbox/pending operations, blob management, integrity tooling, and migration tests.

### M1 — Read-mail vertical slice

- `[x]` Establish the provider and read-mail service foundation.
- `[~]` Implement account persistence and secret storage through `ISecretStore`; account setup UI and OAuth/password flows are not complete.
- `[~]` Implement local folder/message queries, indexing, reader behavior, and FTS search; synchronization does not yet populate and maintain the store end to end.
- `[~]` Implement sanitized content data and remote-content policy; the current renderer is regex-based and the Avalonia message view displays text rather than hosting production HTML.
- `[~]` Implement the true Avalonia Mail UI: the folder pane, message index, reader, search, and basic remote-image controls exist; toolbar actions, account/folder UI, complete state templates, and production integration remain.
- `[ ]` Add focused unavailable-provider and desktop service validation tests.

### Shared Avalonia shell and UI infrastructure

- `[~]` Application/window composition, responsive navigation host, and shell placeholders.
- `[~]` 64px app rail with deferred destinations disabled.
- `[~]` Footer read-mail status and shared state handling; account identity and sync progress are not yet displayed.
- `[ ]` Complete theme/component tokens for spacing, typography, focus, selection, hover, error, warning, chips, badges, cards, and skeletons.
- `[ ]` Complete reusable loading, empty, offline, sync-error/action, partial-data, permission/auth-required, and long-content states.
- `[ ]` Complete localization and accessibility semantics for all visible labels, tooltips, actions, errors, and empty states.
- `[ ]` Define and test responsive pane-collapse behavior and keyboard focus order.
- `[ ]` Add headless coverage for narrow windows, RTL, pseudo-locale, keyboard-only operation, and accessibility states.

### M2 — Compose and write-mail

- `[ ]` Run and record the compose-editor technical spike before committing to production UI.
- `[~]` Implemented a minimal in-shell Compose form with To/Cc/Bcc, subject, body, validation, and save-to-outbox behavior; the separate window and richer editor remain.
- `[~]` Persistent outbox saving exists; drafts, send/save/discard behavior, SMTP boundaries, and undo-send behavior remain.
- `[ ]` Add contact autocomplete and account/secret-store integration.
- `[ ]` Add S/MIME verification, signing, and encryption only after the security design is validated.
- `[ ]` Implement Mail quick reply as part of this milestone rather than as an incomplete M1 feature.

### M3 — Attachments

- `[~]` Implemented an Attachments placeholder with disabled list/grid/by-sender controls; functional views remain.
- `[ ]` Add shared attachment query/filter/group/sort models and local FTS search.
- `[ ]` Add type, sender, date, size, and text filters plus counts and view switching.
- `[ ]` Add inline safe preview, platform open/save actions, and received-in message navigation.
- `[ ]` Apply bounded extraction, safe filenames, MIME/content validation, and platform open-with behavior.

### M4 — Calendar and meeting invites

- `[ ]` Implement local calendar, recurrence, time-zone, reminder, and query pipelines.
- `[ ]` Implement calendar list, mini month, day/week/month views, event grid, and event commands.
- `[ ]` Implement meeting invite cards with conflict, free/busy, accept/tentative/decline, and propose-time states.
- `[ ]` Add CalDAV synchronization after the DAV strategy spike and recorded decision.
- `[ ]` Add Graph calendar/free-busy integration after provider capability decisions.

### M5 — Contacts and cross-links

- `[ ]` Implement contacts list/grouping, avatar, details, edit, and contact actions.
- `[ ]` Add contact-to-mail and contact-to-calendar links and recent message/attachment views.
- `[ ]` Add CardDAV synchronization and later Graph contacts integration.
- `[ ]` Keep messaging-channel rows display-only in v1; do not imply live messaging detection or chat integration.

### Release hardening

- `[ ]` Run Windows, macOS, and Linux CI validation.
- `[ ]` Run performance and memory tests, including the 100k-message FTS/virtualization benchmark.
- `[ ]` Complete accessibility, keyboard, RTL/CJK, pseudo-locale, localization, privacy, and security reviews.
- `[ ]` Validate storage maintenance, packaging, native assets, signing, and distribution readiness.
- `[ ]` Update documentation and explicitly defer or resolve remaining roadmap questions.

## Mock-driven screen inventory and gaps

The `mocks` folder contains eight 2560x1600 light-theme references: Mail, Compose, Meeting invite, Calendar, Contacts, Attachments list, Attachments grid, and Attachments by sender. They are intent-level references, not pixel specifications. The UX and architecture documents remain authoritative for keyboard behavior, localization, accessibility, privacy, and state handling.

| Screen | Required capabilities | Current status |
|---|---|---|
| Mail | App rail, folder pane, new-message action, labels, search, unread-first toggle, message index, reading pane, toolbar, attachment card, quick reply, footer sync status | Three-pane shell, read-mail view model, local repository reads, search, remote-image controls, and basic sanitized-content data path exist; sync-driven population, full HTML host, toolbar commands, account UI, and complete states remain incomplete. |
| Compose | Separate window, recipient chips, body editor, formatting/link/attachment/event actions, drafts, send/save/discard, outbox | Minimal in-shell form with recipient fields, body, validation, and save-to-outbox behavior exists; separate window, editor spike, send flow, attachments, and full draft lifecycle remain. |
| Meeting invite | Invite card, event details, conflict banner, attendee actions, timeline, availability states | Calendar/provider foundations are partial; UI and invite service are not implemented. |
| Calendar | Calendar list, mini month, event creation, day/week/month tabs, event grid | Schema/provider contracts exist; UI, query, recurrence pipeline, and commands remain incomplete. |
| Contacts | Contact list and details, editing, mail/calendar actions, recent messages and attachments | Schema/provider contracts exist; UI and query/action services remain incomplete. |
| Attachments | Filters, counts, list/grid/by-sender views, preview, open/save, message navigation | Schema/blob foundations and a placeholder view with disabled view buttons exist; query/filter/grouping services, functional UI, preview policy, and commands remain incomplete. |

### Shared shell requirements

- 64px dark app rail with Mail, Calendar, Contacts, Attachments, Settings, tooltips, focus states, and keyboard navigation.
- Main content host with screen-level navigation and a footer showing sync/account status.
- Component tokens for spacing, typography, focus, selected/hover/error/warning states, chips, badges, cards, and skeletons.
- State templates for loading, empty, offline, sync error/action, partial data, permission/auth required, and long-content truncation/tooltips.
- Responsive behavior for the 1280x800 reference layout and narrower panes, with minimum widths and collapse rules explicitly defined.
- Localization keys for every visible label, tooltip, status, action, error, and empty state.
- Focus-visible and automation semantics for rail items, list rows, toolbar buttons, filters, tabs, dialogs, and virtualized content.

## Cross-cutting gaps and constraints

### Architecture and data

- `App.UI` needs the remaining Avalonia views, shell navigation, and screen view models.
- `App.Desktop` needs complete Avalonia application/window composition; DI registration alone does not display all mocked screens.
- The `IMessageRenderer` webview boundary needs a host, remote-content policy, CSP, link handling, and HTML/plain-text behavior.
- Read-mail needs durable repository and FTS integration rather than placeholder local-search behavior.
- IMAP operations need folder context for body fetches, flags, and move operations.
- Folder records need unread counts, stable local/server IDs, and synchronization status.
- Message persistence needs a stable uniqueness rule for `(folder_id, server_id)` rather than relying only on local IDs.
- Body caching needs explicit remote-content and renderer state.
- Attachment queries need immutable projection models for list/grid/by-sender presentation.
- Account setup needs password/OAuth flows, account validation, permission/auth-required states, and a user-visible error model.

### Commands, localization, and accessibility

- Register stable command IDs for rail navigation, Mail, Compose, Calendar, Contacts, Attachments, and help/command-bar behavior.
- Define selection, focus, range selection, unread navigation, page movement, and context-sensitive single-key interaction models.
- Do not embed visible English text in views or view models; use resource keys.
- Use localized, culture-aware formatting for dates, times, counts, file sizes, and plural messages.
- Define tooltips, accessible names, focus-visible styling, contrast, keyboard-only operation, reduced-motion behavior, RTL mirroring, and narrow-window behavior.

### Security and privacy

- HTML rendering must enforce the selected sanitizer allow-list, prohibit scripts/forms/external stylesheets, block remote images by default, use strict CSP, and safely handle external links.
- Compose and account setup must keep secrets out of SQLite, logs, view models, and serialized navigation state.
- Durable secret storage must use platform-appropriate key protection; encryption keys must not be stored unprotected beside the secret file.
- Attachment preview/open/save must use bounded extraction, safe names, MIME/content validation, and platform-safe open-with behavior.
- Messaging-channel rows in Contacts must remain stored/displayed-only.

## Technical spikes and decisions required

Before dependent production work, record evidence and decisions in `docs/adr/` for:

- `S1` WebView/sanitization host, CSP, remote-content policy, and safe link handling.
- `S2` CalDAV/CardDAV interoperability and synchronization strategy.
- `S3` Secret-store and S/MIME key storage.
- `S4` Compose editor and HTML/plain-text behavior.
- `S5` Plural/localization workflow.
- `S6` 100k-message FTS and virtualization benchmark.

Also verify package versions, OS/RIDs, licenses, native assets, and advisories for Avalonia, .NET, MailKit/MimeKit, NodaTime, iCal.NET, Magick.NET, BusyBee, SQLite, logging, localization, and candidate libraries. Record approved versions in `Directory.Packages.props` and licensing information in `docs/licenses.md`.

## Open owner decisions

- Define exact responsive breakpoints and pane-collapse order.
- Confirm whether disabled rail entries expose explanatory tooltips.
- Confirm the supported inline-preview MIME types.
- Confirm production WebView and secret-store adapters after the relevant spikes.
- Confirm whether the mock's 1280x800 layout is the minimum supported desktop size.
- Confirm whether server-side search is optional when the provider advertises `ServerSideSearch`; local FTS remains authoritative.
- Confirm whether threading is excluded from the first Mail implementation.
- Confirm the migration/retirement path for the existing C++ scaffold.
- Confirm distribution, signing, and auto-update scope; these remain deferred.

## Acceptance criteria for the current foundation

- The desktop process starts without an account configured.
- Dependency injection resolves `ShellViewModel`, `ReadMailViewModel`, and `IReadMailService`.
- No IMAP connection is attempted until an account is configured.
- Once account configuration exists, the startup-safe provider registration is replaced by the active account provider.
- The main Mail shell can be developed independently of deferred Calendar, Contacts, and Attachments shells.
- Every completed vertical slice includes unit tests, Avalonia Headless coverage where UI is involved, keyboard commands, localized/accessibility text, privacy-safe logging, offline/error states, and cross-platform validation.

## Maintenance rules

- Update this file whenever implementation status, milestone sequencing, an open decision, or a mock/UI gap changes.
- Use `[x]`, `[~]`, and `[ ]` consistently; do not maintain parallel status lists elsewhere.
- Record architecture or security decisions in `docs/adr/` and link them from this tracker.
- Keep product requirements and acceptance targets in the product/architecture documents; this tracker records their implementation status and sequencing.
