# Waraka implementation and progress tracker

This is the implementation-status source of truth. Product requirements remain in documents 01–06. Last reconciled 2026-10-30 against source, the [original audit](code-audit-2026-10-29.md), [remediation ADR 0009](adr/0009-audit-remediation.md), [autoconfiguration ADR 0010](adr/0010-mail-account-autoconfiguration.md) and [implementation ADR 0011](adr/0011-mail-setup-and-attachments-implementation.md).

## Baseline and status legend

Waraka (historical solution name Mailtree) is Byte 10's keyboard-first C#/.NET 10/Avalonia desktop mail, calendar, contacts and attachments client for Windows, macOS and Linux. Bundle ID: `com.byte10.waraka`. License: proprietary. Distribution, signing, auto-update and dark theme remain deferred.

- `[x]` The specified foundation has local evidence; this does not certify an entire milestone.
- `[~]` Implemented in part or awaiting platform/provider acceptance.
- `[ ]` Not implemented or not validated.

SQLite owns durable intent; BusyBee executes jobs. Providers use opaque server identities; UI/query models use local IDs. Core has no UI/I/O dependencies. Desktop composes services.

## Requested next steps 1–6

| Step | Delivered | Still required |
|---|---|---|
| 1. Run three-OS validation | `[~]` Release matrix expanded with native secret checks, isolated Linux Secret Service/no-service cases, TRX artifacts and production-schema benchmark output | Commits d2b255a and 20e082a passed Windows/macOS/Linux, secret scanning and Nextcloud CI. Linux Radicale is owner-deferred; new changes require a fresh run of the active checks. Native HTML acceptance is separate. |
| 2. Close native rendering/secrets spikes | `[~]` Windows native secret round trips, update/delete/migration evidence; existing native adapters; explicit account-free local rendering probe; first-run/Attachments Windows UI inspection | Native WebView/newsletter/security corpus and macOS/Linux native execution. The later synthetic Windows renderer probe succeeded; real-corpus acceptance remains open. S1/S3 remain open. |
| 3. Build account setup/selection | `[~]` Email-first provider autoconfig/ISPDB/MX discovery, editable review, manual fallback, IMAP/SMTP tests, native-secret persistence, remembered active account and account/folder mirror policies. Gmail browser PKCE/state, renewable grant storage/refresh and reconnect implemented | Registered Google client/verification and real-provider acceptance; other consumer OAuth registrations/providers; M365 Graph flow. No invented client credentials are shipped. |
| 4. Validate a mail vertical slice | `[~]` Actual MailKit clients tested over isolated TLS IMAP/SMTP sockets: hierarchy, empty folders, UIDVALIDITY conflict, authentication rejection, bounded MIME-part decode, SMTP Bcc envelope, rejection and uncertain delivery. Durable read/flag/move/Trash/Junk/archive commands and bulk validation implemented | Production-server/Drafts interoperability and IDLE/QRESYNC optimization. Controlled tests remain the default; limited owner-account Inbox/Sent remediation is recorded separately. |
| 5. Finish Mail UX/performance/a11y | `[~]` Setup labels/automation names, command/context/keymap validation and safe fallback, protected text-editing shortcuts, reply/reply-all/forward, plain-text toggle, account-switch guards, paged mail reads and rail contrast fixes. Production-schema 100k search benchmark added | Full focus/screen-reader audit, complete states/translations/keymap, startup target, scrolling and concurrent-sync measurements. Sorting and combined filters are implemented. |
| 6. Build Attachments before Calendar | `[~]` MIME metadata indexing (including headers-only sync), occurrence list/grid/sender groups, filters/count/sort/filename search, 100-item pages, bounded download/dedup, safe save/open, Go to email beyond the first page, PNG/JPEG preview and SQLite thumbnail cache | PDF preview deferred post-launch; additional preview formats deferred; minimum-size layout validation; representative large-data/native layout/codec validation. Calendar/DAV/Contacts/Graph remain planned. |

These steps have concrete implementations and local evidence; the table deliberately retains their remaining acceptance gates.

## Current foundations

- `[x]` .NET solution/project boundaries, STA desktop entry point, worker initialization, Generic Host start/stop and account-free normal startup. No automatic demo seeding. `RenderedShellTests` instantiates actual desktop views/DI.
- `[x]` Forward migration 2 repairs FTS maintenance, server uniqueness, ownership cleanup, draft revisions and retry state. Migration 3 adds mirror inheritance and query indexes. Both populated upgrades have tests and pre-upgrade backup evidence.
- `[~]` IMAP polling persists folders, opaque folder/UIDVALIDITY/UID identities, resumable pages, headers and cached bodies. Server UID snapshots reconcile deletion; no automatic local retention after server deletion. Mirror modes headers/window/full and folder overrides are enforced. Oversized content can leave indexed headers/parts while sync continues.
- `[x]` Queue leases release after execution/failure; SQLite retry state survives restart. Classified failures require explicit refresh where appropriate. Pending flags survive header refresh until replay; local flag updates and server intent commit atomically. Pending/outgoing pages are filtered by account before their limit, so another account's failed backlog cannot starve them. Move actions queue against validated account-owned destinations and never expunge automatically.
- `[~]` Parser-based HTML allow-list, bounded CID raster handling, independent renderer/host CSP, remote blocking/load-once/sender permission, link confirmation, NativeWebView host, plain-text toggle and fallback exist. Native-engine S1 acceptance remains open.
- `[~]` Windows Credential Manager, macOS Keychain and Linux Secret Service adapters exist; no portable file fallback. Windows execution is evidenced. macOS/Linux secret checks pass CI; native HTML and certificate acceptance remain separate.
- `[x]` Privacy sink strips arbitrary messages/properties/scopes/exceptions before file output. No mail/address/token/filename logging was introduced by setup or transfer. Discovery sends domain-only requests; OAuth is a separate explicit action against fixed endpoints.
- `[~]` Compose retains its originating account, builds MIME, validates recipients/headers, saves/reopens/discards/autosaves drafts and queues server revisions. Persistent outbox has five-second undo, known failure retry and uncertain-delivery review/recover-as-draft. Compose attachments, account-owned recipient suggestions, explicit signatures, per-draft undo delay and Windows S/MIME import/sign/encrypt/read states are implemented. Native certificate lifecycle/error UX, cached trust revalidation and broader recipient UX remain acceptance work.
- `[~]` Attachment bytes remain in SQLite with hashes, reference cleanup and bounded streaming. Metadata/transfer/thumbnail/query/view implementations are now functional; the legacy view class name `AttachmentsPlaceholderView` no longer describes its behavior.
- `[ ]` Calendar has a tested iCal.NET/NodaTime document and recurrence boundary. Calendar persistence/views/invites, DAV, Contacts UI/sync and Graph remain planned. Imaging has bounded PNG/JPEG previews.

## Validation evidence and limits

The audit baseline was 39 tests; remediation reached 70. Before analyzer onboarding, the Windows Release build reported **zero warnings/errors** and the suite passed **132 tests**, with **zero failures and one intentional Linux-only skip** (Core 1, Data 8, Sync 4, Integration 81 passed/1 skipped, UI 38). The unavailable-Linux-service test runs in its dedicated CI environment; it is not a Windows capability claim. Analyzer onboarding later reached 133 passing tests and intentionally exposes existing non-security warnings. Current execution evidence is in [remaining-work execution](remaining-work-execution-2026-10-30.md).

Evidence includes `AccountDiscoveryTests`, `AccountSetupTests`, `GoogleMailAuthorizationTests`, `LoopbackMailServerTests`, `MailFeaturePersistenceTests`, `MailFeatureMigrationTests`, `ImageThumbnailTests`, `KeymapAndAttachmentTests`, `MessageNavigationTests`, `RenderedShellTests` and the retained audit regressions. A preceding 130-test run wrote local TRX output to ignored `TestResults/`; final verification of queue isolation and out-of-page navigation used a separate temporary artifacts directory without interacting with the open desktop probe.

- Controlled tests include local TLS sockets, a local OAuth callback and HTTP/DNS/provider fixtures. A limited owner-account remediation confirmed 596 Sent headers and initially 95 Inbox messages; no contents or credentials were extracted. No live Google OAuth acceptance is claimed.
- The resolved dependency vulnerability query on 2026-10-30 reported no known vulnerable packages.
- Windows first-run Settings and empty Attachments were inspected natively. Rail contrast and empty-state layering were corrected from that inspection. A later synthetic native renderer probe succeeded; representative newsletter/security and lifecycle acceptance remain open.
- The production-schema 100k benchmark measured P95 search **23.35 ms** and first 100-message page **2.08 ms**. [Full evidence and limits](performance-2026-10-30.md). This is storage-query evidence, not whole-application startup/scrolling/memory certification.
- macOS/Linux secrets/WebView/codecs, the native newsletter corpus, real Drafts/SMTP/DAV interoperability, complete accessibility and large attachment/concurrent-sync behavior are not certified by local tests.

## Ordered remaining work

1. Baseline three-OS and secret-scanning CI passed for b6c6535. Run each new change through CI; complete native Windows S1/S3 acceptance and the representative newsletter/security corpus. macOS/Linux HTML and S/MIME acceptance gate their later releases.
2. Supply/verify the Google Desktop client for controlled Gmail interoperability. Validate refresh/reconnect, other consumer OAuth providers and account-error UX. M365 remains reserved for Graph.
3. Validate Drafts and real-server corner cases when a disposable mailbox/server is available; add IDLE/QRESYNC without weakening durable polling fallback.
4. Sorting/advanced filters are implemented with paging tests; legacy cached reply metadata recovery is implemented; finish remaining state templates, focus/keymap/screen-reader coverage and launch-language sign-off.
5. Compose attachments, account-owned local recipient suggestions and explicit per-account signatures are implemented. Windows native certificate key use is demonstrated; finish production S/MIME import/management, compose/read/trust integration and broader recipient UX.
6. Finish M3 preview/native/large-data acceptance, then proceed to Calendar/Invites and DAV/Contacts; Graph follows the approved roadmap.
   PDF backend selection is OPEN under T-25/S7. PdfLibCore is a candidate for a bounded rendering spike only; no PDF library or viewer is installed. The [library evaluation](library-evaluation-2026-10-30.md) excludes OutSystems/WebView and AvaloniaCalendarView from the active plan and retains the existing native WebView and iCal.NET/NodaTime choices.
7. Native synthetic-store startup/memory measurements now exist; startup misses the two-second target. Profile startup, then measure virtualized scrolling, concurrent sync and realistic cached attachment-byte workloads.

## Decisions and maintenance

Already decided: Waraka/Byte 10 identity; proprietary license; Graph-only M365; per-account folders before unified inbox; plain text with optional HTML compose; threading deferred unless cheap; server-deletion retention off by default; configurable Alpine-inspired keymap with protected text editing; Google Calendar/People APIs and dark theme deferred. Autoconfiguration is DECIDED in ADR 0010; implementation defaults/evidence are in ADR 0011.

S1/S2/S3/S5/S6 remain evidence gates. Translator fixtures are incomplete translations. The supported main-window minimum is 1024×768 logical pixels (ADR 0012); validation at that size remains outstanding. The owner accepted PNG/JPEG-only embedded previews for the first Windows release; other formats use explicit Save/Open. Current Mail layout breakpoints are implementation choices, not new owner-approved product requirements. Historical contacts without reconstructable account ownership and preserved duplicate mail must not be guessed away.

A feature is complete only when requirement IDs, meaningful tests/actual Headless UI, keyboard/localization/accessibility/privacy, offline/error behavior and three-platform validation are evidenced. Update this tracker whenever code, schema, decisions or acceptance evidence change; preserve historical audit results as historical evidence.

## Owner scope update (2026-10-30, ADR 0012)

Quality/security tooling (ADR 0013): shared SDK/Sonar analyzer and NuGet Audit policy, whitespace verification, Gitleaks CLI history/worktree scans, a local PowerShell entry point and weekly/push/PR CI are authored. Existing quality warnings remain visible; security/nullable findings and high/critical advisories gate checks. See [policy and limitations](code-quality-and-security.md). Three-platform and secret-scanning CI passed for d2b255a and 20e082a; Linux Radicale is owner-deferred; the known failure is retained for manual investigation.

Windows 11 x64 ships first, using the development PC as the initial performance reference; macOS and Linux follow with their own native validation. Launch languages are English, Spanish, French and Swahili; S/MIME starts with imported software certificates. S2 first tests controlled Radicale and Nextcloud servers. Embedded PDF preview/S7 is post-launch; safe explicit external opening covers PDFs initially. These choices narrow release gates but do not close unexecuted spike tests or complete translations.

## Active execution of items 1–7

See [execution evidence](remaining-work-execution-2026-10-30.md), [ADR 0014](adr/0014-mail-completion-and-validation.md) and the [translation guide](translation-guide.md). These are partial completions, not a claim that the seven-item list or M2–M6 is finished. Google registration is unavailable and the owner reconfirmed controlled tests only. Translation reviewer assignment remains outstanding.

Validation branch d2b255a passed the three-OS tests, secret scanning and Nextcloud protocol spike in run 41129610399. Linux Radicale failed with an unexpected connection close; the owner has deferred that investigation. Legacy cached RFC reply metadata is now recovered offline where present, with a persistent Reply All warning otherwise. See the execution record for commit-specific limits.

## Merge review and concrete next steps (2026-10-30)

The validation branch is being integrated into master with its startup optimization and accepted PNG/JPEG preview scope. The latest local suite passes 154 tests with one platform-specific skip; formatting and redacted worktree secret scanning pass. Fresh CI is required for the merged revision. Existing non-security analyzer warnings remain visible.

1. DEFERRED by owner: Linux Radicale premature-response investigation. The workflow keeps it available through an explicit manual input; Nextcloud, three-platform tests and secret scanning remain active. Production DAV still requires implementation and acceptance.
2. Complete native Windows lifecycle and real-certificate acceptance. Required view-boundary sanitization plus CSP passes 40 synthetic native cases; the owner keeps the real-newsletter corpus pending. Windows certificate import/sign/encrypt/read states are implemented; finish cached trust revalidation and lifecycle/error UX.
3. Reply threading/recovery and controlled Drafts/IDLE paths are implemented. Finish QRESYNC state/delta handling and broader server corner cases while retaining durable polling.
4. Validate the 1024×768 layout, focus/screen-reader paths and bounded PNG/JPEG decoding; review the complete Spanish/French/Swahili drafts with assigned human reviewers.
5. Continue startup profiling (measured median 2.19 seconds; target below two), then scrolling, concurrent sync and realistic cached attachment workloads.
6. Build production DAV discovery/persistence and Calendar/Invites/Contacts in roadmap order; Graph follows. Google interoperability awaits owner registration and remains controlled-test-only meanwhile.

Fluent is already the installed base theme (T-03), so a light-theme styling pass is current scope. Dark theme, PDF previews and additional image codecs remain deferred. See the [execution record](remaining-work-execution-2026-10-30.md) for detailed evidence and limitations.

Merge commit `00d1ada` was pushed to master. A subsequent Fluent presentation pass explicitly selects light mode, shares styling with Headless tests, aligns control corners/spacing and accent actions with the UX tokens, and leaves dark theme deferred. All 42 UI tests pass; native visual/scaling acceptance remains open.

## Active follow-up (owner requested items 2–6)

Linux Radicale is deferred rather than fixed or accepted. Two draggable, keyboard-focusable mail dividers are implemented; widths survive compact-layout transitions during the view lifetime and can be reset through `mail.layout.reset`. `mail.layout.mailboxes` and `mail.layout.headers` focus the corresponding divider. Native GridSplitter arrow behavior remains in use.

Reply drafts preserve In-Reply-To and bounded References through draft reopening and outbox recovery. Recovery retains bounded attachment bytes and Bcc; protected outgoing recovery fails closed when content cannot be recovered. Cached message bodies retain attachment metadata and their S/MIME verification snapshot.

Windows software-certificate import, explicit certificate selection, signing, strict recipient encryption and protected reading/trust-state plumbing are implemented with controlled validation. Imported private keys remain non-exportable in CurrentUser/My; no root trust is installed. A generated-certificate regression proves signing/decryption and rejects tampering and mismatched identities. Additional platform and native UI acceptance remain required.

Inbox IDLE wakeups are implemented alongside durable polling, with per-account provider leases capped at four. QRESYNC state/delta application remains separate work. Translation review assignment is pending owner input; the newsletter corpus, full native accessibility, performance and production Calendar/DAV/Contacts/Graph work remain active.

Required view-boundary sanitization now runs off the UI thread, in addition to provider sanitization and CSP. Missing/rejected policies keep readable plain text; stale render completions are discarded. Forty synthetic native checks pass with zero loopback connections/HTTP requests. Their explicit teardown now exits without the earlier Chromium cleanup diagnostic; normal-window close/cancel behavior remains a separate acceptance item. The owner explicitly keeps the real-newsletter corpus pending. See ADR 0015 and the execution record.

Neutral es/fr/sw files now contain complete, unreviewed drafts for all 263 source keys, with satellite-set parity, placeholder and plural tests. Human review and full native layout/screen-reader acceptance remain required. The next implementation slice is Calendar persistence and a usable local Calendar UI, followed by invites and production DAV/Contacts in roadmap order; QRESYNC and cached certificate-trust revalidation remain parallel mail follow-ups.

Owner-approved encrypted draft policy: encrypt server draft bodies/attachments to self; keep local-only until a usable personal certificate is selected. Encrypted replies/forwards inherit protection. Recovery preserves existing edits and atomically cancels the outgoing reservation. Headers and local compose JSON remain readable; earlier uploaded copies are not retracted.
