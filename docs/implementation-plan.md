# Mailtree implementation plan

## Understanding

Mailtree is a cross-platform, keyboard-first desktop email client for Windows, macOS, and Linux using C#/.NET and Avalonia. It is local-first and privacy-focused, with IMAP/SMTP and Microsoft Graph mail, CalDAV/CardDAV calendar and contacts, a first-class attachments view, SQLite/FTS5 storage, and strict localization, accessibility, security, and offline behavior requirements.

The repository currently contains the product and architecture documentation plus an existing Visual Studio C++ project scaffold. The implementation must establish the documented .NET/Avalonia solution without silently discarding or repurposing that scaffold.

## Assumptions

- .NET 10 LTS and Avalonia Fluent are the starting defaults, with versions verified and pinned before implementation.
- M0 is the required first milestone; no feature milestone should begin until its foundations and required spikes have written ADRs.
- Approved directions now include CommunityToolkit.Mvvm + Microsoft.Data.Sqlite, the `IMessageRenderer` webview boundary, OS-specific secret-store adapters, plain-text plus optional HTML compose, and SmartFormat.NET for plural formatting. Concrete webview/secret-store packages, DAV interoperability, translator workflow, and licensing still require validation or owner decisions.
- M365 uses Graph for mail/calendar/contacts; generic IMAP/SMTP and consumer-provider behavior follows the decisions and ADR outcomes.
- The existing documentation is authoritative; any change to a DECIDED item requires owner approval, and any change to a DEFAULT requires an ADR.

## Approach

Start by reconciling the current repository baseline with the documented .NET architecture, then establish a buildable multi-project solution that enforces the dependency direction (`Core` at the center, `Desktop` as composition root) and central package management. Complete the technical spikes that can invalidate foundational choices before committing to provider and UI implementations. Build the store, command/localization/security foundations with tests, then deliver vertical slices in the documented milestone order.

Use requirement IDs as the traceability unit for tests, pull requests, and acceptance criteria. Every vertical slice must include unit tests, Avalonia Headless coverage where UI is involved, keyboard commands, localized/accessibility text, privacy-safe logging, offline/error states, and cross-platform CI validation. Keep durable work in SQLite and use BusyBee only as an execution queue.

## Key files

- `AGENTS.md` - mandatory working agreements, status semantics, security rules, and definition of done.
- `docs/01-product-spec.md` - scope, requirement IDs, acceptance targets, and non-functional requirements.
- `docs/02-architecture.md` - project boundaries, provider interfaces, sync, threading, UI, and rendering safety.
- `docs/03-tech-decisions.md` - technology decisions, open decisions, dependency verification rules, and ADR expectations.
- `docs/04-data-model.md` - initial SQLite schema and migration/blob rules.
- `docs/05-ux-and-keyboard.md` - screens, tokens, commands, localization, and accessibility requirements.
- `docs/06-roadmap-and-open-questions.md` - milestone order, spikes, risks, and owner decisions.
- `docs/mock-ui-gap-analysis.md` - mock screen inventory, implementation gaps, and UI sequencing decisions.

## Risks and open questions

- The repository contains an existing `mailtree.vcxproj` and `mailtree.slnx` C++ scaffold even though the product specification calls for C#/.NET/Avalonia. The migration/retirement path must be explicitly decided before changing solution structure.
- S1 HTML rendering and S3 secret/S/MIME storage are security-critical; production paths must not be built around unverified libraries.
- S2 DAV support and S4 compose editor can materially affect interfaces and milestone scope.
- SQLite blob growth, FTS5 availability, native Magick.NET assets, Linux Secret Service availability, and Google OAuth verification require explicit validation.
- Application identity is Waraka, owned by Byte 10 / Byte10.com, with bundle identifier `com.byte10.waraka`. The software license is proprietary; distribution/signing/auto-update are deferred.

## Steps

1. **Establish the repository baseline and owner decisions** — reconcile the existing C++ scaffold with the intended .NET architecture, create the solution/project layout and test projects, add repository metadata, and record unresolved Q1–Q10 items without inventing values.
2. **Verify and record foundational dependencies** — inspect current stable versions, supported OS/RIDs, licenses, native assets, and advisories for Avalonia, .NET, MailKit/MimeKit, NodaTime, iCal.NET, Magick.NET, BusyBee, SQLite, logging, localization, and candidate libraries; pin approved versions in `Directory.Packages.props` and create `docs/licenses.md` plus ADRs.
3. **Run the required technical spikes** — complete S1 webview/sanitization host, S2 CalDAV/CardDAV strategy, S3 secret store and S/MIME key storage, S4 compose editor, S5 plural/localization workflow, and S6 100k-message FTS/virtualization benchmark; record evidence and decisions in `docs/adr/` before dependent production work.
4. **Implement M0 application foundations** — wire the Generic Host and DI in `App.Desktop`, Fluent tokens and compiled bindings in `App.UI`, localization with runtime switching/pseudo-locale, command registry and JSON keymaps with conflict detection, redacted Serilog logging, platform paths, and an `IClock`/NodaTime policy.
5. **Implement the local store and durable work model** — add forward-only migrations, SQLite WAL/FTS5 setup, serialized writes and read services, repositories/query services, account/folder/message/attachment/calendar/contact schemas, outbox and pending operations, blob deduplication/refcounts, startup migration backup, integrity/size tooling, and migration tests.
6. **Implement provider abstractions and sync infrastructure** — define Core provider/capability/error contracts, add `IJobQueue`/BusyBee wiring, `SyncScheduler`, persisted cursor recovery, idempotent keyed jobs, retries/backoff/jitter, optimistic pending operations, conflict policy, progress events, and offline/auth/rate-limit error mapping. **Complete.**
7. **Deliver the M1 read-mail vertical slice** — implement account setup and OAuth/password flows through `ISecretStore`, IMAP folder/window sync, message index and reader, sanitized HTML/plain-text rendering with remote-content policy, FTS search, keyboard navigation, virtualized lists, and Headless tests for loading/offline/error/partial-data/accessibility states. **Complete.**
8. **Build the mock-driven Avalonia shell and shared UI infrastructure** — create the application/window composition, responsive navigation host, 64px app rail with all destinations visible and deferred destinations disabled, footer sync/account status, theme/component tokens, focus-visible styling, reusable loading/empty/offline/error/partial/auth/long-content templates, localization/accessibility semantics, and responsive pane-collapse behavior with headless coverage. **In progress: shell, Mail/Attachments placeholders, disabled destinations, and responsive navigation implemented.**
9. **Deliver M2 write-mail and M3 attachments** — implement Compose as a separate window with drafts, contact autocomplete, persistent outbox/undo-send/SMTP, and S/MIME verification then sign/encrypt; implement attachment list/grid/by-sender views with filters, grouping, sorting, local FTS search, inline safe preview, platform open/save, and message navigation. Mail quick reply is deferred to this compose milestone. Server-side search remains an optional optimization; local FTS is authoritative. **Planned from mock review.**
10. **Deliver calendar, meeting invites, and contacts** — implement local calendar/recurrence/time-zone pipeline, reminders, invite cards with conflict and free/busy unknown states, then DAV sync/CardDAV contacts, followed by Graph mail/calendar/contacts/free/busy; implement Contacts social/messaging rows as stored/display-only in v1 and add cross-links to Mail, Calendar, and Attachments.
11. **Complete cross-platform hardening and release readiness** — run the Windows/macOS/Linux CI matrix, performance and memory tests, accessibility/keyboard audit, RTL/CJK/pseudo-locale tests, security/privacy review, storage maintenance tests, packaging and native-asset validation, update documentation, and resolve or explicitly defer remaining roadmap questions.

## Mock-driven decisions and open questions

- The first shell shows all rail destinations, but Calendar, Contacts, and Attachments remain visibly disabled until their milestones are implemented.
- The mock layout is responsive; no fixed minimum desktop size is assumed. Pane collapse rules and keyboard focus order must be specified and tested.
- Mail quick reply is deferred to M2 Compose rather than implemented as a partial M1 feature.
- M3 attachment preview includes an inline safe preview plus platform open/save actions, subject to the WebView/file-safety spikes.
- Local FTS remains authoritative. Provider server-side search is an optional optimization when the capability is advertised.
- Remaining owner decisions: exact responsive breakpoints/collapse order, whether disabled rail entries expose explanatory tooltips, the supported inline preview MIME types, and the final production WebView and secret-store adapters.
