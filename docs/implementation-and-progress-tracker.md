# Waraka implementation overview

Last reconciled: 2026-10-31. **The single source of truth for requirements, backlog, current per-requirement status and ordered next deliveries is [01-product-spec.md](01-product-spec.md#7-current-implementation-and-acceptance-register).** This file is a derived overview. Update the canonical register first; do not append competing task lists here.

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
| UI completeness | Named metadata gaps are implemented with local tests: unread badges/refresh, original-account From, readable dates/sizes/types and sender identity/initials/page/full counts. Full target keymap, formal accessibility/scaling and human translation review remain open (UX-4, KEY/I18N) |
| Account/mail reliability | Removal confirmation flow, other OAuth providers/Google registration, QRESYNC, real Drafts/provider interoperability, certificate lifecycle/current-trust revalidation (ACC-1/4/5, MAIL-6/7/9) |
| Attachment safety | Centralized category/origin/trust handoff, local scan states/backend, constrained decoder worker and expanded hostile corpus (SEC-1/2/3/5) |
| Query performance | Exact-runtime/skewed multi-account query plans, measured composite indexes, collation/count/substring/paging improvements (PERF-1) |
| Calendar/invites | Persistence and usable views, full editing/reminders/notifications, iTIP responses/conflicts/availability/import-export (CAL/INV) |
| DAV/Contacts/Graph | Production discovery/sync/persistence, Contacts UI and vCard, linked mail/files, Graph/MSAL implementation (ACC-2, CON, CAL-4, ACC-1) |
| Release acceptance | Fresh revision-specific CI, native HTML/lifecycle/newsletters, language review, cold-start/scrolling/whole-process-memory/cached-byte and accessibility evidence (REL-1, SEC-6, UX-4, NFR, QUAL-1) |

Account removal service exists but its confirmation UI remains pending. Unread-count badges and selection-safe refresh are now implemented. Attachment Open currently confirms and launches through the OS; it has no integrated scan verdict/origin handoff. Calendar/Contacts navigation stays disabled. `App.Dav` and `App.Graph` are project shells; their existence and a successful DAV spike do not establish production functionality.

The owner also requested tasks, to-dos, Keep-style personal notes, per-entry colors/type inference and travel buffers/time-to-leave notices. These are queued as CAL-5–9 in the canonical register, with delivery phase, task/note models and any routing/location integration explicitly OPEN. The product spec contains the travel brainstorming; no external service or location collection has been enabled.

## Evidence

Latest local quality run: **215 passed, one Windows-skipped Linux-specific test** (Core 11, Data 9, Sync 4, Integration 115 passed/1 skipped, UI 76); audited restore, Release build, whitespace and redacted history/worktree Gitleaks pass. Non-gating analyzer warnings remain. This is local evidence for the redesign, not fresh remote CI or complete v1 acceptance.

Older commits d2b255a/20e082a passed active Windows/macOS/Linux, secret scanning and Nextcloud CI. Their results do not certify the current revision. Linux Radicale investigation remains owner-deferred/manual. Windows 11 x64 ships first; macOS/Linux native acceptance gates their later releases. The owner keeps the real-newsletter corpus pending and controlled Google/mailbox tests in use.

Historical detail: [mail/native/performance execution](remaining-work-execution-2026-10-30.md), [redesign execution](ui-redesign-execution-2026-10-30.md), [initial audit](code-audit-2026-10-29.md), [quality policy](code-quality-and-security.md), [ADR 0015](adr/0015-windows-smime-idle-and-local-calendar-foundations.md), [ADR 0016](adr/0016-mock-guided-desktop-redesign-and-appearance.md). Canonical deferred/non-goal scope and next deliveries are sections 7.5 and 8 of the product spec.


Required design experiments and remaining original spike acceptance are in [product spec section 9](01-product-spec.md#9-spikes-needed-and-remaining-validation-gates), with requirement links, exit evidence and delivery dependencies.


Delivery 1 local completion and current limits: [2026-10-31 execution record](ui-completeness-execution-2026-10-31.md). Next implementation slice is S8 / attachment handoff; no scanner or new handoff protection was added by this UI work.

Reader follow-up: visible Archive/Delete/Star-Unstar alongside replies, list star indicators, received/message dates, a sender card and copy commands are locally implemented. Migration 4 stores server receipt time separately; historical cached rows remain explicitly unknown until header refresh. MAIL-10 is now implemented under the owner’s simplified plain-text/no-draft/no-S/MIME scope.

The mail usability follow-up adds attachment/unread markers, separators and right-aligned dates, all eight sort directions, visible-reader read-state updates, sender copy icons, To/Cc recipients, message-scoped attachment presentation, selectable plain/native content, opaque link targets and recovery from temporary fallback, plus the existing manual sync command exposed as a button. Current scope/acceptance is canonical MAIL-1/2/4/5/10; query-scale, native/provider and later-OS acceptance remain open.

Quick-reply correction: an open editor follows the selected message, including recipient, subject, references and quote; unsent text and send/undo state are kept per message in memory. The reply quotes the original subject/body with a visible preview. Selection and body readiness are rechecked before send, and completion of an earlier send cannot mutate the next editor. Encrypted quoting remains in full Reply. See the updated MAIL-10 and execution record.

Appearance follow-up: Quick reply is now an open/close toggle that retains in-memory text; HTML reader background/text/links follow light/dark semantic tokens and update when the theme changes, using the retained browser and existing content/link safeguards.

## GitHub execution tracking

[Waraka Build](https://github.com/users/ckimaita/projects/2) now tracks actionable backlog slices, original/additional spikes and explicitly deferred/proposed work. See [the issue/requirement map](github-project-backlog.md) for stable links. Requirements, acceptance and ordered deliveries remain canonical in the product spec; board fields are operational status, not a second specification. S8 is the next Ready investigation; estimates, iterations and assignees were not invented. The existing JMAP issue remains an unscheduled proposal.

Printing (MAIL-11), offline link lists (SEC-7), tracking-parameter cleanup (SEC-8) and evaluation of curated YARA-compatible scanning (SEC-9) were added to the canonical backlog and GitHub execution board on 2026-10-31. None is implemented; S17–S19 require evidence/ADRs and launch phase remains undecided. No feed updates, new network permissions or scanner dependency were enabled.

S8 workshop: attachment category policy is owner-decided in [ADR 0017](adr/0017-attachment-handoff-category-policy.md). Confirmation on every Open, blocked Open/warned Save for unavailable origin protection, eligible Open with scanner-unavailable notice and no native-rejection override are also owner-decided. Native implementation/validation has not started.

YARA local scanning direction is owner-decided in [ADR 0018](adr/0018-yara-scanning-direction.md). S9 [#12](https://github.com/ckimaita/waraka/issues/12) is closed as superseded; its uncompleted behavior/platform validation transfers to S19 [#70](https://github.com/ckimaita/waraka/issues/70) and scanner implementation [#30](https://github.com/ckimaita/waraka/issues/30). This is not implemented protection or completed validation; runtime/binding/ruleset details remain pending.
