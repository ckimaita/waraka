# Waraka implementation and progress tracker

This is the implementation-status source of truth. Product requirements and acceptance criteria remain in documents 01–06. Status is based on source and tests, not mocks or package presence. Last updated 2026-10-29 after the [source audit](code-audit-2026-10-29.md) and [remediation ADR 0009](adr/0009-audit-remediation.md).

## Baseline and status legend

Waraka (historical solution name Mailtree) is Byte 10's keyboard-first C#/.NET 10 / Avalonia desktop mail, calendar, contacts, and attachments client for Windows, macOS, and Linux. Bundle ID: `com.byte10.waraka`. The license is proprietary; distribution, signing, and auto-update remain deferred (ADR 0008).

- `[x]` A specific implementation foundation is complete with the cited local evidence; this does not imply an entire feature is release-ready.
- `[~]` Implemented in part or awaiting platform/server acceptance.
- `[ ]` Not implemented or not validated.

SQLite owns durable intent. BusyBee executes jobs. Providers use opaque server IDs; UI/query models use local IDs. Core has no UI/I/O dependencies; Desktop composes services.

## Current snapshot

- `[x]` C++ scaffold replaced by `Mailtree.slnx` and .NET project boundaries.
- `[x]` Conventional STA entry point, worker-thread initialization, Generic Host start/stop, and account-free startup. Normal startup no longer seeds demo mail. `RenderedShellTests` resolves the desktop graph, starts the host, and instantiates actual views.
- `[x]` Forward migration 2 repairs FTS content/index maintenance and message uniqueness, adds account-work/owned-contact cleanup, attachment release triggers, sender permissions, durable draft revisions, and retry state. Existing databases are backed up before an upgrade. `MailIntegrityTests` upgrades a populated version-1 database and checks search/update/delete behavior.
- `[~]` Actual IMAP polling sync now persists server folder paths, opaque folder/UIDVALIDITY/UID identities, paged checkpoints, headers, and cached bodies. Server UID snapshots reconcile deleted messages. Body reads resolve the stored account/provider identity. Flag/move operations and SMTP exist. IDLE/QRESYNC optimization, folder-level mirror policies, complete MIME attachment indexing, and real-server validation remain.
- `[x]` Queue leases release after execution, including failures. Recovery scans configured IMAP accounts and pending work; SQLite stores classified retry state. `QueueLifetimeTests` and `AuditRegressionTests` cover execution/requeue and durable retries.
- `[~]` Parser-based allow-list sanitization, bounded CID raster embedding, independent renderer/host CSP, remote-image blocking, load-once, persisted sender permission, URL confirmation, and a NativeWebView host are implemented. Plain-text mail and native-load fallback are readable. S1's real-engine/newsletter tests on all three OSes remain outstanding.
- `[~]` Native Windows Credential Manager, native macOS Keychain, and Linux Secret Service adapters exist. The portable predictable-key fallback fails closed. Verified migration removes legacy Windows file entries only after native-store verification. Windows native round-trip/migration tests exist; macOS/Linux platform execution remains outstanding.
- `[x]` A logging-wide privacy sink removes arbitrary messages, properties, scopes, and exceptions before file output. `PrivacyLogTests` exercises content-bearing structured fields and exceptions. Diagnostic detail is deliberately minimal until a reviewed content-free schema is added.
- `[~]` Shell notification, new-message navigation, compose view-model assignment, separate compose windows, responsive pane collapse, executable command IDs, JSON key dispatch, help/command palette, localized labels, runtime language switching, language discovery/persistence, and Settings storage tools exist. Full keymap/action coverage, focus/a11y audits, and all screen-state templates remain.
- `[~]` Compose uses MimeKit, account/recipient/header validation, five-second durable undo-send, SMTP envelope handling, safe retry/uncertain-delivery states, local draft autosave/reopen/discard, and queued server draft revisions. Settings also supports failed/interrupted-send recovery as drafts. Real SMTP/Drafts interoperability, attachment composition, autocomplete, signatures, configurable send delay, and S/MIME remain.
- `[~]` Attachment blob storage streams bounded data, verifies hashes, deduplicates storage, and reconciles references during message/account deletion. Attachments UI remains a placeholder; extraction, filtering, preview/open/save, and thumbnails remain M3 work.
- `[ ]` Calendar, invites, DAV, Graph, and Imaging feature implementations remain planned. Their project files and provider/schema contracts are foundations only.

## Validation evidence and limits

The audit's initial baseline was 39 passing tests, including two empty template tests and no instantiated UI. The empty tests have been removed. The current suite includes real Avalonia.Headless views, desktop graph/lifetime, localization/plural rules, migration/indexing, streaming/storage maintenance, native Windows credentials, privacy logging, durable sync, MIME/undo/uncertain-delivery, and draft revision regressions. The final Windows Release run passed **70 tests**, with zero failures/skips (Core 1, Data 7, Sync 4, Integration 26, UI 32). See the audit follow-up for the original baseline and final command.

- Windows solution build and test execution are performed locally with native credential access.
- NuGet's vulnerability query reported no known vulnerable packages in the resolved solution graph on 2026-10-29.
- `.github/workflows/validate.yml` defines Windows/macOS/Linux Release builds/tests; the workflow has not been run from this workspace.
- These tests use controlled provider doubles; no real mail account was contacted and no real email was sent.
- Native macOS/Linux secret storage, three-platform WebView behavior, a representative newsletter corpus, real-server IMAP/SMTP/DAV interop, accessibility screenshots, and 100k-message performance are not certified by these tests.

## Ordered next work

1. `[ ]` Complete S1 native WebView and S3 secret-store platform validation, including Linux without Secret Service. Keep missing-runtime text fallback and unavailable-secret errors honest.
2. `[ ]` Add a localized account setup/active-account flow with password/OAuth lifecycle and per-account/folder mirror-policy configuration. Startup selects an existing IMAP account; interactive setup is not yet implemented.
3. `[~]` Validate the real-server Mail vertical slice, including hierarchy, UIDVALIDITY changes, empty folders, provider errors, cursor recovery, server deletions, drafts, and SMTP delivery. Add IDLE/QRESYNC optimization and complete read-state/toolbar/bulk actions.
4. `[~]` Settings now lists failed/interrupted outgoing items and can recover them as durable drafts without re-sending. Validate this recovery UX and real SMTP failure classifications. Never blindly replay uncertain delivery; explicit refresh resets classified account failures.
5. `[~]` Finish UI state templates, keyboard focus behavior and configurable-keymap validation, automation names, first-run/help, and view-level a11y coverage. Arabic/Japanese/Russian fixtures demonstrate the pipeline but are incomplete translations.
6. `[ ]` Finish M2 compose attachments, contact autocomplete, signatures, and S/MIME after key/certificate validation.
7. `[ ]` Implement M3 functional Attachments list/grid/by-sender views before Calendar/Invites and Contacts milestones.
8. `[ ]` Benchmark the production schema and virtualized lists at 100k messages; validate memory/startup/scrolling targets and storage-size limits against realistic data.

## Milestones and mock gaps

| Milestone/screen | Implemented | Remaining acceptance work |
|---|---|---|
| M0 foundations | Solution, package pins/license register/ADRs, host/DI, clock, commands, localization, privacy boundary, schema/migrations, durable queue foundations | Native/platform spikes, full CI execution, translator workflow sign-off, perf benchmarks |
| M1 Mail | 64px rail, folder/index/reader sources, local search/read queries, polling sync, cached body path, safe rendering boundary, image controls, commands and responsive layout | Account setup/OAuth, complete mirror policies and incremental optimization, full toolbar/bulk actions, MIME attachment indexing, states, cross-platform/server/a11y validation |
| M2 Compose | Separate windows, recipient fields/plain text, MIME construction, drafts/autosave/reopen/discard, SMTP, undo-send, uncertain-delivery persistence | Real Drafts/SMTP interop and review-UX validation, attachments, autocomplete, signature, S/MIME |
| M3 Attachments | Metadata/blob schema, bounded streaming/dedup/reference handling, placeholder with disabled view selectors | File-first list/grid/by-sender, filters/counts/sorts, filename search, preview, safe open/save, thumbnails and Go to email |
| M4 Calendar/Invites | Schema and provider interfaces | Local calendars, day/week/month UI, recurrence/time zones/reminders, import/export, invite card/replies/conflicts/availability |
| M5 DAV/Contacts | Provider interfaces and contact schema/ownership path | DAV discovery/two-server spike, contacts list/detail/edit, CardDAV sync, mail/attachment cross-links, display-only social/channel fields |
| M6 Graph | Project and provider interfaces | Mail/calendar/contacts/free-busy provider, MSAL/OAuth and capability validation |
| M7 hardening | Three-OS CI workflow authored; storage integrity/usage/compaction available in Settings | Run CI, complete performance/a11y/language/privacy audits, validate native assets; distribution policy remains deferred |

Mocks are structure/hierarchy references, not pixel requirements. Their rich-text buttons, attachment-content search, channel messaging/history, and unconditional attendee availability do not expand v1 scope. Mocks are 2560×1600 images of a 1280×800 reference layout.

## Decisions and unresolved details

Already decided: Waraka/Byte 10 identity and bundle ID; proprietary license; C++ replacement; plain text plus optional HTML compose; Graph-only M365; per-account folders before unified inbox; threading deferred unless cheap after M1; server-deletion retention off by default; proposed keyboard keys approved; Google Calendar/People APIs and dark theme remain deferred. See ADR 0008.

Still requiring evidence or owner input when the dependent work is reached:

- S1: native WebView behavior/security on all OSes; candidate selection is not platform approval.
- S2: DAV discovery, REPORT, sync tokens, and two-server round trips. WebDAVClient is a transport candidate, not a completed DAV provider.
- S3: native secret/key storage and S/MIME certificate use on all OSes. Linux must fail clearly without a service; no file fallback.
- S5: complete translations and translator workflow; fixtures and passing formatter tests do not constitute launch-language sign-off.
- S6: production-schema filtering/joins/deletion/index rebuild, concurrent sync, and virtualized scrolling/memory performance.
- The minimum supported window size, preview MIME set, and optional provider-side search policy still need acceptance. Current code collapses folders below 900px and uses a single Mail pane below 650px; the shell minimum remains 640×480. These are implementation breakpoints, not new owner-approved size requirements.
- Legacy contacts without an account ownership record and duplicate messages preserved during migration cannot have their original ownership reconstructed safely. New contacts can carry account ownership; old data is preserved rather than guessed away.

## Definition of done and maintenance

A feature is complete only when its requirement IDs, unit/integration and actual Headless UI tests, keyboard path, localization/accessibility, privacy-safe logging, offline/error behavior, and Windows/macOS/Linux validation are evidenced. A compiled candidate or passing model test is insufficient.

Update this tracker when scope, schema, implementation, or acceptance evidence changes. Keep product requirements in the specification; record new technical decisions in ADRs. Retain links to meaningful tests rather than parallel unchecked status lists elsewhere.
