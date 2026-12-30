# 03. Tech decisions

Status legend is in `AGENTS.md`. Owner scope updated 2026-10-30 in ADR 0012. Accepted directions do not imply completed platform validation; implementation evidence is in the progress tracker.

## 1. Platform and stack
| ID | Decision | Status | Notes |
|---|---|---|---|
| T-01 | Desktop only: Windows, macOS, Linux | DECIDED | Windows 11 x64 first release; macOS and Linux later (ADR 0012). One Avalonia desktop head. No mobile heads. |
| T-02 | .NET 10 LTS, C# | DEFAULT | Use the newest LTS at project start. Do not enable trimming or NativeAOT in v1 (Magick.NET native binaries, MailKit, reflection-heavy libs). |
| T-03 | UI: Avalonia, Fluent theme, compiled bindings | DECIDED | Pin the latest stable at project start in `Directory.Packages.props`. |
| T-04 | MVVM toolkit and data access library | DECIDED | CommunityToolkit.Mvvm + Microsoft.Data.Sqlite + a thin SQL mapper. FTS5 and migration behavior remain implementation-validation requirements. |
| T-05 | DI/Hosting/Config: Microsoft.Extensions.* | DEFAULT | Generic host for DI, configuration, logging, hosted services. |
| T-06 | Tests: xUnit, Avalonia.Headless for UI, integration tests against local IMAP/CalDAV test servers | DEFAULT | Test servers run in CI containers (Linux job only). |
| T-07 | CI: GitHub Actions, matrix windows/macos/linux | DEFAULT | Unsigned builds in v1; signing and packaging after license/distribution decision. |
| T-08 | License and distribution | PARTIALLY DECIDED | Waraka by Byte 10 / Byte10.com will use a proprietary license. Distribution, signing, and auto-update are deferred. |

## 2. Libraries named by the owner
| Library | Role | Status | Notes and risks |
|---|---|---|---|
| Avalonia | UI | DECIDED | No built-in HTML view and no rich-text editor; see T-20, T-21. |
| MailKit / MimeKit | IMAP, SMTP, MIME, S/MIME | DECIDED | Use IDLE, CONDSTORE/QRESYNC when offered. MimeKit has S/MIME contexts; how keys and certs are stored per OS is OPEN (S3). |
| iCal.NET (Ical.Net) | iCalendar parse/build, recurrence | DECIDED | Convert to NodaTime types at the boundary. Verify how the chosen version handles time zones and RRULE expansion before relying on it. |
| NodaTime | All dates and times | DECIDED | See rules in 02-architecture. |
| Magick.NET | Image decode, thumbnails | DECIDED | Ships native binaries per platform; pick the Q8 variant unless 16-bit is needed; check size and license. Limit memory/resource use when decoding untrusted images. |
| BusyBee | In-memory background job queue | DECIDED | Verified 2026-10-28 from https://github.com/mikasjp/BusyBee (Apache-2.0). It is an **in-memory** queue built on .NET channels with DI, parallelism limit, bounded/unbounded queues, per-job timeouts, failure/timeout/cancel handlers and OpenTelemetry hooks. **It has no persistence, no scheduling and no built-in retries.** Consequences below (T-10). |
| SQLite | Local store | DECIDED | Single file, WAL mode, FTS5 enabled. Confirm the chosen SQLite package ships FTS5 on all three OSes. |

## 3. Questions the owner left open, now answered
| ID | Decision | Status | Notes |
|---|---|---|---|
| T-30 | Logging: Microsoft.Extensions.Logging abstraction, Serilog as the provider, rolling file sink | DEFAULT | Add a redaction layer: no bodies, subjects, addresses, tokens or filenames. Log level configurable; diagnostics bundle export is a later feature. |
| T-31 | Internationalization: `.resx` resources behind a localization service and an Avalonia markup extension | DECIDED | Use SmartFormat.NET 3.6.2 for plural-capable formatting behind the localization service. Launch languages: English (en-US), Spanish, French and Swahili (ADR 0012). Runtime-switch tests pass; complete translations, reviewer assignment and translator workflow remain acceptance work. |

## 4. Decisions that follow from owner choices
| ID | Decision | Status | Notes |
|---|---|---|---|
| T-10 | Durable work lives in SQLite, not in BusyBee | DEFAULT | BusyBee runs jobs; the **outbox**, sync cursors and pending changes are persisted in tables and re-enqueued at startup. Recurring work (periodic sync, reminder checks) is driven by an app scheduler (`PeriodicTimer` in a hosted service) that enqueues into BusyBee. Retry with exponential backoff and jitter is implemented in the app's `IJobFailureHandler` plus the outbox. All jobs must be idempotent. |
| T-11 | Mail backends: `IMailProvider` with ImapMailProvider (MailKit) and GraphMailProvider (Microsoft Graph SDK + MSAL) | DECIDED | M365 uses Graph only in v1; IMAP is for consumer providers (Q3, ADR 0008). Graph implementation remains planned. |
| T-12 | OAuth2 via MSAL (Microsoft) and a loopback-redirect flow with PKCE (Google and others) | DEFAULT | Gmail IMAP needs a restricted Google scope; production use may require Google app verification. See risk R2. |
| T-13 | Calendar and contacts sync via CalDAV/CardDAV using WebDAVClient plus iCal.NET and a vCard library | DEFAULT | Evaluate WebDAVClient 3.3.0 as the WebDAV transport; keep CalDAV/CardDAV discovery, REPORT, sync-token, ctag/etag, and capability mapping in `App.Dav`. Google CalDAV/CardDAV coverage remains limited (risk R3). |
| T-14 | Local store: one SQLite file, blobs in a separate table, WAL | DECIDED (one file) / DEFAULT (blob layout) | See 04-data-model. Use incremental blob I/O for large attachments. |
| T-15 | Credential storage via an `ISecretStore` abstraction: Windows Credential Manager/DPAPI, macOS Keychain, Linux Secret Service (libsecret) | DECIDED | Use the abstraction with OS-specific adapters and a clear error when Linux Secret Service is unavailable. The concrete adapter libraries remain implementation choices subject to validation. |
| T-16 | Offline depth: configurable per account/folder, default window 90 days | DECIDED | |
| T-17 | Keymap: Alpine-inspired, configurable, data-driven | DECIDED | |
| T-18 | S/MIME only (no PGP) in v1 | DECIDED | Imported personal .p12/.pfx software certificates first; smartcards/hardware tokens deferred beyond v1. Native private-key integration remains S3 acceptance work (ADR 0012). |
| T-20 | HTML mail rendering: sanitized HTML in an embedded webview, always | DECIDED | Use `Avalonia.Controls.WebView` as the selected candidate, behind `IMessageRenderer`, with the approved sanitizer/CSP/remote-content policy. Complete the Windows x64 prototype before the first release, then validate macOS/Linux before their releases (ADR 0012). |
| T-21 | Compose editor | DECIDED | Plain text with optional HTML fallback; rich editing is not required for v1. |
| T-22 | Secrets and tokens never logged | DECIDED | |
| T-23 | No encryption of the SQLite file | DECIDED | |
| T-24 | Email-address setup through Thunderbird-compatible autoconfig and ISPDB | DECIDED | Provider/ISPDB XML, DNS/MX discovery, local placeholders, editable review and manual fallback are implemented under ADRs 0010/0011. DnsClient 1.8.0 and an offline Public Suffix List are pinned; no ISPDB snapshot is bundled. Preserve Graph-only M365. Platform/real-provider acceptance remains open. |
| T-25 | PDF attachment rendering backend | OPEN — S7; post-launch | PdfLibCore 2.5.0 is a source-reviewed candidate for page rasterization, not an adopted viewer/dependency. Validate an explicitly pinned maintained PDFium build, native ABI/RIDs, hostile-file bounds/isolation and keyboard-accessible Avalonia presentation before adoption. See the [2026-10-30 library evaluation](library-evaluation-2026-10-30.md). |

The same evaluation leaves OutSystems/WebView out of the active dependency plan: its Avalonia 11/CEF baseline and deployment/security costs do not justify replacing T-20. AvaloniaCalendarView is excluded because no explicit license was found and the inspected WIP source has compatibility/localization/month-grid gaps. iCal.NET and NodaTime remain the calendar-domain choices. Neither evaluation changes an owner-decided dependency.

## 5. Verify-before-use checklist (for every dependency)
Current stable version and release date; maintenance activity; license; supported .NET and OS targets; native assets per RID; known security advisories; one-paragraph note in an ADR if it is core.

## Mock-guided appearance update (2026-10-30)

The owner requested the whole implemented UI follow `mocks/New-UI.html` as a guide, retaining existing features, with light and dark themes. [ADR 0016](adr/0016-mock-guided-desktop-redesign-and-appearance.md) records the top-navigation/default styling and persisted System/Light/Dark implementation. Avalonia Fluent remains selected; no new UI dependency is added. Attachment handoff, database tuning and remaining security recommendations are queued in [the backlog](backlog.md).

## Attachment handoff category policy

[ADR 0017](adr/0017-attachment-handoff-category-policy.md) records the owner-decided eligible Open versus Save-only categories, no in-app launch bypass and native security rejection handling. The owner also decided confirmation on every Open, warned Save when origin protection is unavailable (Open blocked), eligible Open with an explicit scanner-unavailable notice, and no native-rejection override. S8 remains open for native technical decisions and prototype evidence. This is not implemented protection.

YARA local scanning direction is owner-decided in [ADR 0018](adr/0018-yara-scanning-direction.md). S9 [#69](https://github.com/ckimaita/waraka/issues/69) is closed as superseded; its uncompleted behavior/platform validation transfers to S19 [#69](https://github.com/ckimaita/waraka/issues/69) and scanner implementation [#29](https://github.com/ckimaita/waraka/issues/29). This is not implemented protection or completed validation; runtime/binding/ruleset details remain pending.

[ADR 0019](adr/0019-windows-attachment-handoff-boundary.md) records the DEFAULT Windows native-worker/staging implementation supported by S8 synthetic evidence. Native prompt states remain prompts, origin/native rejection cannot be bypassed, and production acceptance is partial; it does not alter the owner policy or adopt YARA dependencies.

[ADR 0020](adr/0020-print-release-office-scope-and-leftover-recovery.md) records owner decisions: printing is required for first Windows release; initial Office Open supports verified macro-free .docx/.xlsx/.pptx while legacy/unverified packages stay Save-only; retry owned temporary leftovers at startup, skipping locked files and active instances and excluding saved attachments. Printing, package inspection and startup recovery still need implementation/acceptance; normal shutdown cleanup is already implemented.

## Ready-work implementation update — 2026-11-01

See [execution evidence](ready-work-execution-2026-11-01.md) and [ADR 0021](adr/0021-ready-mail-and-attachment-boundaries.md) for current boundaries, implementation and remaining acceptance. This supersedes earlier statements that Office inspection, owned startup cleanup, printing, provider labels or CONDSTORE/QRESYNC were wholly unimplemented. Windows image isolation is a spike, not production preview integration. Native printer/keyboard, compose IME/accessibility, destination-handler and later-OS gates remain open; real newsletters remain owner-pending. No new dependencies are introduced.

[ADR 0022](adr/0022-windows-image-isolation-candidate.md) records the evidence-backed Windows AppContainer/Job Object candidate and the remaining production/platform gates.

## Owner-approved lean Windows v1 — 2026-11-01

[ADR 0023](adr/0023-lean-windows-v1-scope.md) supersedes broader launch gates. Windows only; accept newsletter fidelity limitations; local Calendar/Contacts; required #72 Library with receipt attachment-text/OCR post-v1. DAV/Graph, later platforms, expanded tasks/notes/travel/free-busy, #71, YARA/feed and broad compatibility/performance campaigns are post-v1. Preserve the essential security/reliability floor. Canonical product-spec section 8 now contains the five-step delivery sequence; no feature is considered implemented by this scope cut.

## Local workspace implementation — 2026-11-01

[ADR 0024](adr/0024-local-calendar-and-contact-workspaces.md): schema 6 marks intentionally local contacts without adopting historical unowned rows. Core-backed local contact CRUD/search and compose suggestions, and local Calendar persistence plus bounded appointment/agenda editor are implemented. Windows host navigation enables the actual local pages; Ctrl+Alt+C/ Ctrl+Alt+A and named commands provide keyboard access. Calendar grid/exception UI, reminders, ICS/vCard import/export and the required Library extraction remain incomplete. Launch-language additions need human review. Use the [finite Windows release checklist](windows-v1-release-checklist.md), not superseded broad acceptance campaigns.

## Calendar grid / Contacts transfer continuation — 2026-11-01

[ADR 0025](adr/0025-calendar-grids-and-local-vcard-transfer.md) and [execution evidence](calendar-contacts-execution-2026-11-01.md) record culture-aligned day-cell grids/navigation and bounded local vCard import/export. Existing UID/raw columns now round-trip, without a migration or new dependency. Native picker/locale acceptance remains; exception editing, reminders, ICS and #72 remain incomplete. Pushed baseline 721392d has successful Windows CI; subsequent local work is not covered by that remote run.

## Contacts-first batch and ATT-9

[ADR 0026](adr/0026-contacts-first-editing-and-attachment-scope.md) and [execution evidence](contacts-first-execution-2026-11-01.md) record the local card/editor workflow, per-address compose/copy, dirty-edit/close guards, search/limit feedback, and global role-scoped attachment exclusions with explicit message access preserved. No migration/dependency is added. Contacts activity remains next; Calendar follows Contacts and #72 remains required. These changes are local, with publication/native review still open.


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
