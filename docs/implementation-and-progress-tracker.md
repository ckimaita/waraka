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

[Waraka Build](https://github.com/users/ckimaita/projects/2) now tracks actionable backlog slices, original/additional spikes and explicitly deferred/proposed work. See [the issue/requirement map](github-project-backlog.md) for stable links. Requirements, acceptance and ordered deliveries remain canonical in the product spec; board fields are operational status, not a second specification. S8 is the active investigation; estimates, iterations and assignees were not invented. The existing JMAP issue remains an unscheduled proposal.

Printing (MAIL-11), offline link lists (SEC-7), tracking-parameter cleanup (SEC-8) and evaluation of curated YARA-compatible scanning (SEC-9) were added to the canonical backlog and GitHub execution board on 2026-10-31. None is implemented; S17–S19 require evidence/ADRs and launch phase remains undecided. No feed updates, new network permissions or scanner dependency were enabled.

S8 workshop: attachment category policy is owner-decided in [ADR 0017](adr/0017-attachment-handoff-category-policy.md). Confirmation on every Open, blocked Open/warned Save for unavailable origin protection, eligible Open with scanner-unavailable notice and no native-rejection override are also owner-decided. The Windows implementation is now wired under ADR 0019; broader native acceptance remains open.

YARA local scanning direction is owner-decided in [ADR 0018](adr/0018-yara-scanning-direction.md). S9 [#69](https://github.com/ckimaita/waraka/issues/69) is closed as superseded; its uncompleted behavior/platform validation transfers to S19 [#69](https://github.com/ckimaita/waraka/issues/69) and scanner implementation [#29](https://github.com/ckimaita/waraka/issues/29). This is not implemented protection or completed validation; runtime/binding/ruleset details remain pending.

S8/#20 are In progress: [ADR 0019](adr/0019-windows-attachment-handoff-boundary.md) wires the shared checked service into attachment Save/Open. [Windows evidence](s8-windows-handoff-spike-2026-10-31.md) includes native policy/origin checks, missing/changed/deleted files and worker cancellation/cleanup. The production-flow probe validates final Save bytes/origin, a confirmed fake-launcher Open, both native-required confirmations and original-name rejection without overwriting a destination.

Current repository quality gate: restore/audit, Release build, whitespace, **255 tests passed/1 existing platform skip**, and history/worktree Gitleaks clean. Added 14 service tests and 2 headless tests on top of the 24 policy cases. Existing non-gating analyzer warning debt remains. Office inspection, successful-copy cleanup/lifecycle, broader destination/native-handler and macOS/Linux acceptance remain open; no malware verdict or release approval is claimed.

Owner decision (2026-10-31): remove opened temporary attachment copies when Waraka closes. Shutdown cancels/drains active handoffs, then attempts deletion only of this session’s tracked private staging directories, off the UI thread. Locked/inaccessible files are left intact without forcing external applications closed or weakening permissions. Saved files are not deleted. The Open warning explains that external use should finish before Waraka closes. Crashes/forced termination and leftover-copy recovery remain #19 acceptance limits. This supersedes the earlier indefinite-retention/cleanup-choice notes.

Shutdown-cleanup validation: full quality gate passed with 255 tests/1 existing platform skip, dependency audit/build/formatting and secret scans clean. Fourteen handoff-service tests include pending-confirmation cancellation, saved-file preservation and locked-copy retry. Resource-disposal follow-up also passed the targeted Release tests. Normal shutdown cleanup is implemented; crashes/forced exit and leftover recovery remain open.

Ready-board review: [eight Ready issues assessed](ready-issues-review-2026-10-31.md). #43 is now In progress: an ordinary cached empty/attachment-only message no longer retries a body fetch merely because text/HTML are null. S/MIME unavailable/decryption retries remain intact. Eight controlled regression cases add cache-miss/reconnect and reopened-database draft/operation/uncertain-send evidence. Wider NFR-4 acceptance remains open; no other priority or iteration was changed.

[ADR 0020](adr/0020-print-release-office-scope-and-leftover-recovery.md) records owner decisions: printing is required for first Windows release; initial Office Open supports verified macro-free .docx/.xlsx/.pptx while legacy/unverified packages stay Save-only; retry owned temporary leftovers at startup, skipping locked files and active instances and excluding saved attachments. Printing, package inspection and startup recovery still need implementation/acceptance; normal shutdown cleanup is already implemented.

## Ready-work implementation update — 2026-11-01

See [execution evidence](ready-work-execution-2026-11-01.md) and [ADR 0021](adr/0021-ready-mail-and-attachment-boundaries.md) for current boundaries, implementation and remaining acceptance. This supersedes earlier statements that Office inspection, owned startup cleanup, printing, provider labels or CONDSTORE/QRESYNC were wholly unimplemented. Windows image isolation is a spike, not production preview integration. Native printer/keyboard, compose IME/accessibility, destination-handler and later-OS gates remain open; real newsletters remain owner-pending. No new dependencies are introduced.

Latest local gate: **298 passed, one Linux-only skip**, audited restore/Release build/whitespace/Gitleaks history and worktree scans passed. This supersedes older test counts below/above; fresh remote platform results have not been obtained for these unpublished changes.

## Search folders / Library split — owner decision 2026-11-01

[#71](https://github.com/ckimaita/waraka/issues/71) covers SF-1 message-first saved search folders only. [#72](https://github.com/ckimaita/waraka/issues/72) covers LIB-1–5: rename Attachments to Library, preserve Files, and ship item-first Links, Codes & bookings, Receipts tabs with a prerequisite versioned local extraction pipeline. One source message can produce multiple items; grouped items preserve source occurrences. S20 gates Library storage/reconciliation, parsing/security and detailed UX decisions. Canonical scope and queued status are in product-spec section 4.13. The 10–16 day estimate applies only to original saved-query/regex scope; Library requires a fresh estimate. Neither story is implemented by this documentation update.

## Owner-approved lean Windows v1 — 2026-11-01

[ADR 0023](adr/0023-lean-windows-v1-scope.md) supersedes broader launch gates. Windows only; accept newsletter fidelity limitations; local Calendar/Contacts; required #72 Library with receipt attachment-text/OCR post-v1. DAV/Graph, later platforms, expanded tasks/notes/travel/free-busy, #71, YARA/feed and broad compatibility/performance campaigns are post-v1. Preserve the essential security/reliability floor. Canonical product-spec section 8 now contains the five-step delivery sequence; no feature is considered implemented by this scope cut.

## Local workspace implementation — 2026-11-01

[ADR 0024](adr/0024-local-calendar-and-contact-workspaces.md): schema 6 marks intentionally local contacts without adopting historical unowned rows. Core-backed local contact CRUD/search and compose suggestions, and local Calendar persistence plus bounded appointment/agenda editor are implemented. Windows host navigation enables the actual local pages; Ctrl+Alt+C/ Ctrl+Alt+A and named commands provide keyboard access. Calendar grid/exception UI, reminders, ICS/vCard import/export and the required Library extraction remain incomplete. Launch-language additions need human review. Use the [finite Windows release checklist](windows-v1-release-checklist.md), not superseded broad acceptance campaigns.

Latest checkpoint: [lean-v1 execution](lean-v1-execution-2026-11-01.md), **307 passing / one Linux-only skip**, full local quality gate passed. Steps 1/2/4 are partial; Library #72 and the final release pass remain incomplete. This supersedes older counts and current-scope statements.

## Calendar grid / Contacts transfer continuation — 2026-11-01

[ADR 0025](adr/0025-calendar-grids-and-local-vcard-transfer.md) and [execution evidence](calendar-contacts-execution-2026-11-01.md) record culture-aligned day-cell grids/navigation and bounded local vCard import/export. Existing UID/raw columns now round-trip, without a migration or new dependency. Native picker/locale acceptance remains; exception editing, reminders, ICS and #72 remain incomplete. Pushed baseline 721392d has successful Windows CI; subsequent local work is not covered by that remote run.

Latest local continuation gate: **324 passing / one Linux-only skip**, audited restore/Release build/format/Gitleaks passed. Calendar grids/navigation and bounded vCard transfer now have implementation evidence under ADR 0025; native picker, reminders, exceptions, ICS and Library remain open. Older counts and missing-grid/vCard statements are historical.

Next implementation batch: ATT-9 ([#73](https://github.com/ckimaita/waraka/issues/73)), Ready/P1, excludes Sent/Drafts/Junk/Trash from global Files browsing while preserving message-scoped attachments. No code change yet.

## Current product priority: Contacts before Calendar

Owner clarification: first use is personal email. Finish Contacts #40 usability and mail/compose integration first, with attachment exclusion #73 in the next batch. Calendar #32/#34 follows; Calendar and Library #72 both remain required v1. The canonical sequence is product-spec section 8; no new compatibility or provider campaign is added.

## Contacts-first batch and ATT-9

[ADR 0026](adr/0026-contacts-first-editing-and-attachment-scope.md) and [execution evidence](contacts-first-execution-2026-11-01.md) record the local card/editor workflow, per-address compose/copy, dirty-edit/close guards, search/limit feedback, and global role-scoped attachment exclusions with explicit message access preserved. No migration/dependency is added. Contacts activity remains next; Calendar follows Contacts and #72 remains required. These changes are local, with publication/native review still open.

Latest local gate for the Contacts-first batch: **333 passed / one Linux-only skip**, audited restore/build/format/Gitleaks passed. New metadata/search/card/edit and ATT-9 implementations remain local; contact activity and native review still remain before Calendar resumes.

## Initial save-sender scope — historical, superseded below

[#74](https://github.com/ckimaita/waraka/issues/74) / CON-6: Phase 1 adds a sender-card action to prefill the local contact editor, review duplicates and require explicit Save without losing current edits. Ready/P1, first Windows release, Contacts-first batch. Phase 2 parses already-local signatures for reviewed additional details; its release timing is not assigned and it does not block Phase 1 or authorize external services. The prior implementation batch is committed locally as f1d4d31, not pushed.

## Revised #74 scope and separate signature follow-up

Owner selected both outgoing recipients and filtered incoming senders. [#74](https://github.com/ckimaita/waraka/issues/74) / CON-6 remains Ready/P1 for Windows v1, replacing the prior manual sender action: automatic capture with provenance, bulk/generic filtering, duplicate/correction protection and persistent suppression. Initial outgoing scope is To/Cc after acknowledged submission; no silent historical backfill. [#75](https://github.com/ckimaita/waraka/issues/75) / CON-7 now owns signature suggestions separately (Backlog, phase undecided). Provenance is distinct from ownership/trust; contact creation does not whitelist mail or enable remote content. No implementation is claimed by this scope update.


## Automatic useful-contact capture — 2026-11-01

[ADR 0027](adr/0027-automatic-useful-contact-capture.md) records CON-6/#75 implementation: incoming selected-header classification, acknowledged outgoing To/Cc, bounded durable jobs, provenance/review and origin filters, persistent removal suppression, pause/enable and configurable exact generic-address rules. Schema 7 preserves historical origins as unknown, avoids historical backfill, and records source ownership. This supersedes earlier unimplemented/Ready statements for #74. Signature parsing #75 remains Backlog. Previously local f1d4d31/9582b49 and scope commit 711a100 are now published on master.

Validation: full audited restore, Release build, whitespace gate, **362 passed / one Linux-only skip**, and Gitleaks history/worktree scans passed. Controlled transport, migration and headless checks use fixtures; native Contacts workflow/accessibility and human translations remain open. Next: contact-linked recent mail/files and focused Contacts review, then Calendar and required Library #72. No completion of those later steps is claimed.


## Contact-linked activity and focused review — 2026-11-01

[ADR 0028](adr/0028-contact-linked-local-activity.md): Contacts now shows selected-account recent messages and Files side by side with exact multi-address sender/To/Cc matching, source-message navigation and View all files. Schema 8 indexes senders/recipients and bounded existing cached metadata without fetching mail or creating contacts. Files retain ATT-9 exclusions; selection/account guards reject stale results. Local Windows light/dark and keyboard review found unclear empty panels, now corrected. Native clipboard/pickers and screen-reader acceptance remain open; Contacts #40 is not blanket release-accepted.

Full quality gate: audited restore, Release build, whitespace, **366 tests passed / one Linux-only skip**, Gitleaks history/worktree scans. This supersedes earlier contact-activity-unimplemented statements/counts. Approved steps 1–3 are implemented/published, step 4 has focused review evidence and explicit remaining native checks; Calendar workflows (step 5) and required Library #72 (step 6) remain implementation work. No signature parsing is added.


## Calendar transfer, recurrence and edit safety — 2026-11-01

[ADR 0029](adr/0029-local-calendar-transfer-and-occurrence-editing.md): bounded transactional ICS transfer, preserving event updates, single-occurrence edit/cancel with stable original identity, overlapping moved instances, repeat presets and explicit New/Edit/read-only states are implemented. Unsaved edits survive selection/re-entry and close asks before discard; pending work is awaited. Viewer/event zones are independent. Keyboard defaults: Ctrl+N, F2, Ctrl+S, Ctrl+Shift+I/E. The isolated native review verified navigation/editor layout and led to quieter today styling, toolbar spacing, empty-day feedback and editor focus improvements.

Full quality gate: **374 passed / one Linux-only skip**, audited restore/Release build, whitespace and Gitleaks history/worktree checks. This supersedes earlier claims that ICS/exception UI are wholly absent. Step 5 remains in progress: persisted desktop reminders, remaining Calendar polish and native picker/accessibility acceptance are not complete. Step 6 / Library #72 remains required and unimplemented. Owner selected skipping encrypted messages during extraction, masked codes, a 10-minute likely-expired heuristic and optional clipboard clearing off by default; remaining S20 design/corpus work is still open.


## Persisted Calendar reminder implementation — 2026-11-01

[ADR 0030](adr/0030-persisted-local-calendar-reminders.md) records schema 9, provider-free bounded BusyBee scanning with a persisted cursor, source-fingerprint checks, deduplicated claims/retries/crash uncertainty, Calendar reminder controls/status and generic Windows notification requests. Supported single DISPLAY pre-start minute/hour alarms round-trip in the editor; other imported actions/formats remain inert. No package was added. This supersedes earlier reminder-unimplemented statements, but does not close native visible-delivery/OS-policy acceptance or remaining Calendar visual work.

Full quality gate: **384 passed / one Linux-only skip**, audited restore/Release build, whitespace and Gitleaks history/worktree scans. Existing retry rows survive upgrade and global local jobs need no mail account. Steps 1–3 are published and step 4 has focused review evidence; step 5 has the Calendar transfer/exception/reminder implementation with stated acceptance gaps. Step 6 / Library #72 is next and remains unimplemented pending the S20 spike. Owner Library defaults/quality/retention decisions are recorded in the canonical product spec.


## S15 bounded-input evidence — 2026-11-01

[ADR 0031](adr/0031-bounded-local-calendar-input-subset.md) and the [controlled spike report](spikes/s15-local-calendar-input-2026-11-01.md) define the accepted explicit-file Calendar subset before Library booking integration: linear lexical limits, basic daily/weekly/monthly/yearly recurrence, known Tzdb/Windows zone IDs and unambiguous single-instance exceptions. Unsupported combinatorial rules, VTIMEZONE blocks and malformed/ambiguous resources are refused without modifying the source. Full quality gate: **400 passed / one Linux-only skip**, audited restore/build, whitespace and Gitleaks scans. S15/#18 stays partial: hard containment/native hostile-input acceptance remains in the essential release floor. This is not general calendar interoperability certification.


## S20 Library design snapshot — 2026-11-02

[ADR 0032](adr/0032-item-first-library-extraction-and-reconciliation.md) and the [S20 report](spikes/s20-library-extraction-2026-11-02.md) record the selected bounded design, owner privacy/retention/quality choices and a reusable 39-case synthetic harness. Field-aware synthetic precision/recall is 100% for these fixtures; this is not representative-mail accuracy. Determinism, resource limits, no URL fetching, decimal storage and correction/dismissal retention experiments pass. Full gate: **401 passed / one Linux-only skip**, restore audit/build/whitespace/Gitleaks. Production extraction storage, background jobs and Library tabs remain next; no LIB-1–5 completion is claimed.


## Production Library pipeline increment - 2026-11-02

The S20 extractor has moved into App.Mail; the synthetic harness exercises that production engine. Schema 10, bounded snapshots, guarded transactional commits, local BusyBee jobs and upstream structured-data preservation are implemented. Focused Data tests verify idempotency/version reruns, account ownership, stale-result rejection, body eviction/state retention and exact decimals; an integration test executes the local worker. No new dependency or external fetch was introduced. Library query/review service and item-first tabs/actions remain next; no end-to-end LIB acceptance or representative-mail quality claim is made.

Validation for this increment: **412 passed / one Linux-only skip**; audited restore, Release build, whitespace verification and Gitleaks history/worktree scans passed. Existing analyzer warnings remain.

## Delivery priority update - 2026-11-02

Owner directed the next batch to the Library presentation after pipeline publication b47d9ff. Treat LIB-5 as the active screen/navigation slice while preserving the existing Files workspace; follow with item-first Links, Codes & bookings, and Receipts. Required behavior to complete is detailed in #72 and LIB-2–5: source counts/provenance and Go to email, explainable hidden link noise and protected explicit open/copy, masked codes with inline copy and safe clipboard options, reviewed booking-to-calendar, editable receipt fields with uncertainty review, exact decimal totals by currency and safe CSV. Representative-mail accuracy remains a separate release gate; no completion is inferred from the synthetic fixtures.

## Library presentation implementation checkpoint - 2026-12-30

The presentation has a working first pass in the desktop UI: Library tabs with Files continuity, Links/Codes/Receipts browsing and filtering, source navigation, protected link opening, masked code actions, receipt edits/review, filtered multi-page CSV export, currency totals, and a message-reader code chip. Stories #93–97 are documented in [library-presentation-stories.md](library-presentation-stories.md) and remain in progress. Latest #93 pass adds explicit no-account guidance, local-only/pending explanation, account invalidation and regression tests. Latest #94 pass adds unique-destination pagination and a regression test, but that test currently fails on NULL handling in `ExtractionRepository.QueryAsync`. Latest focused results: **109 UI headless tests passed; Data tests 31 passed / 1 failed**. GitHub CLI is unauthenticated and API connectivity is blocked, so hosted issue states could not be updated. Work is left uncommitted for owner commit.


### Contact history threads

CON-8 is documented as remaining Contacts work: group contact mail by normalized subject by default, provide a persisted flat-list option, and let users remove only Waraka’s local contact-history association/preferences without deleting source mail. Confirmation, undo/retention clarity, account isolation, and exact message navigation are required.
