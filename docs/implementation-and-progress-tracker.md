# Waraka implementation overview

Last reconciled: 2026-10-30. **The single source of truth for requirements, backlog, current per-requirement status and ordered next deliveries is [01-product-spec.md](01-product-spec.md#7-current-implementation-and-acceptance-register).** This file is a derived overview. Update the canonical register first; do not append competing task lists here.

## What exists

- Desktop .NET/Avalonia solution, DI/host, asynchronous startup, central package management and application boundaries.
- SQLite/WAL, forward migrations/backups, FTS5, durable jobs/outbox/operations, account ownership and privacy-safe logging.
- IMAP/SMTP account setup/selection, provider autoconfig/ISPDB/MX review/manual fallback, mirror policies, renewable Google OAuth infrastructure (controlled tests only).
- Folder/header/body sync and caches, paging/search/filter/sort, bulk mail actions, Inbox IDLE wakeups, bounded provider leases and polling fallback.
- Plain-text compose, local/server drafts, attachments/signatures/local recipient suggestions, configurable undo, SMTP and uncertain-delivery recovery; reply metadata retained.
- Windows software-certificate import/native S/MIME sign/encrypt/decrypt/trust snapshots; encrypted server drafts to self and local-only fallback until a usable certificate is selected.
- Sanitized HTML/native host guard/CSP, remote-content and link controls, plain fallback; 40 synthetic Windows native security cases passed.
- File-first attachments list/grid/sender grouping, queries, bounded download, SQLite deduplication and PNG/JPEG thumbnails/previews; explicit temporary Open/Save.
- Mock-guided top navigation and presentation across implemented screens, saved System/Light/Dark appearance, two adjustable mail dividers, fixed compose action footer and shared dialogs.
- Resource-based runtime localization, command registry/editable keymap/help/palette, complete **unreviewed** es/fr/sw resource drafts.
- A tested iCal.NET/NodaTime document/recurrence boundary. This is not a working Calendar workspace.

## What is not complete

| Area | Remaining work (canonical IDs) |
|---|---|
| UI completeness | Unread folder badges, From/account presentation, received dates/friendly attachment metadata, sender-group details/count semantics, full states/keymap/accessibility/scaling review (MAIL-1/6, ATT-1/2/5, UX-4, KEY/I18N) |
| Account/mail reliability | Removal confirmation flow, other OAuth providers/Google registration, QRESYNC, real Drafts/provider interoperability, certificate lifecycle/current-trust revalidation (ACC-1/4/5, MAIL-6/7/9) |
| Attachment safety | Centralized category/origin/trust handoff, local scan states/backend, constrained decoder worker and expanded hostile corpus (SEC-1/2/3/5) |
| Query performance | Exact-runtime/skewed multi-account query plans, measured composite indexes, collation/count/substring/paging improvements (PERF-1) |
| Calendar/invites | Persistence and usable views, full editing/reminders/notifications, iTIP responses/conflicts/availability/import-export (CAL/INV) |
| DAV/Contacts/Graph | Production discovery/sync/persistence, Contacts UI and vCard, linked mail/files, Graph/MSAL implementation (ACC-2, CON, CAL-4, ACC-1) |
| Release acceptance | Fresh revision-specific CI, native HTML/lifecycle/newsletters, language review, cold-start/scrolling/whole-process-memory/cached-byte and accessibility evidence (REL-1, SEC-6, UX-4, NFR, QUAL-1) |

The account removal service and unread-count query already exist; their missing UI is explicitly recorded rather than counted as complete. Attachment Open currently confirms and launches through the OS; it has no integrated scan verdict/origin handoff. Calendar/Contacts navigation stays disabled. `App.Dav` and `App.Graph` are project shells; their existence and a successful DAV spike do not establish production functionality.

The owner also requested tasks, to-dos, Keep-style personal notes, per-entry colors/type inference and travel buffers/time-to-leave notices. These are queued as CAL-5–9 in the canonical register, with delivery phase, task/note models and any routing/location integration explicitly OPEN. The product spec contains the travel brainstorming; no external service or location collection has been enabled.

## Evidence

Latest local quality run: **186 passed, one Windows-skipped Linux-specific test** (Core 11, Data 9, Sync 4, Integration 111 passed/1 skipped, UI 51); audited restore, Release build, whitespace and redacted history/worktree Gitleaks pass. Non-gating analyzer warnings remain. This is local evidence for the redesign, not fresh remote CI or complete v1 acceptance.

Older commits d2b255a/20e082a passed active Windows/macOS/Linux, secret scanning and Nextcloud CI. Their results do not certify the current revision. Linux Radicale investigation remains owner-deferred/manual. Windows 11 x64 ships first; macOS/Linux native acceptance gates their later releases. The owner keeps the real-newsletter corpus pending and controlled Google/mailbox tests in use.

Historical detail: [mail/native/performance execution](remaining-work-execution-2026-10-30.md), [redesign execution](ui-redesign-execution-2026-10-30.md), [initial audit](code-audit-2026-10-29.md), [quality policy](code-quality-and-security.md), [ADR 0015](adr/0015-windows-smime-idle-and-local-calendar-foundations.md), [ADR 0016](adr/0016-mock-guided-desktop-redesign-and-appearance.md). Canonical deferred/non-goal scope and next deliveries are sections 7.5 and 8 of the product spec.


Required design experiments and remaining original spike acceptance are in [product spec section 9](01-product-spec.md#9-spikes-needed-and-remaining-validation-gates), with requirement links, exit evidence and delivery dependencies.
