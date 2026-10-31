# 06. Roadmap, spikes, risks and open questions

Current requirement/backlog status and the only ordered work queue live in [the product register](01-product-spec.md#7-current-implementation-and-acceptance-register). This roadmap describes milestone dependencies, spikes, risks and decisions; milestone descriptions are targets, not completion claims.

## 1. Milestones (DEFAULT order; each ends with a runnable build on all three OSes)
**M0: Foundations and spikes.** Solution skeleton, central package management, CI matrix, Fluent theme + tokens, DI/host, localization layer with pseudo-locale, command registry + data-driven keymap, SQLite file + migrations + FTS5, logging with redaction, BusyBee wiring with a persisted outbox skeleton. Run spikes S1-S4 and write ADRs.
**M1: Read mail (IMAP).** Email-address-first account setup using Thunderbird-compatible provider autoconfig and ISPDB (ACC-6, ADR 0010), editable/manual fallback, password + OAuth2, folder sync with windowing, message index, reader with sanitized HTML webview, search, keyboard navigation for index/reader/folders.
**M2: Write mail.** Compose window, drafts, outbox with undo-send, SMTP, contact autocomplete (local addresses first), S/MIME verify then sign/encrypt.
**M3: Attachments view.** Extraction into `attachments`, list/grid/by-sender, filters, preview, thumbnails (Magick.NET), safe open/save, "Go to email". This depends only on the store, so it can run in parallel with M2.
**M4: Calendar and invites.** Local calendar, iCal.NET + NodaTime pipeline, day/week/month, recurrence, reminders, invite card, iTIP replies, conflict detection, availability panel.
**M5: DAV sync.** CalDAV + CardDAV clients, discovery, delta sync, contacts UI with social handles, channel fields and contact-scoped attachments/messages.
**M6: Microsoft Graph.** Mail, calendar, contacts, free/busy for attendees via Graph.
**M7: Polish.** Languages, RTL pass, performance against 100k-message store, and accessibility audit. Distribution, signing, and auto-update remain deferred; packaging policy requires that later decision. Mock-guided light/dark appearance is implemented under ADR 0016; full visual, scaling and accessibility acceptance remains open.

## 2. Spikes (each produces an ADR with evidence)
| ID | Question | Done when |
|---|---|---|
| S1 | Which webview control renders sanitized HTML on Windows, macOS and Linux with remote content blocked and scripts off? | A prototype renders 20 real-world newsletters on all OSes; limits and licensing recorded. |
| S2 | CalDAV/CardDAV: existing library or custom client? Discovery and sync-token behavior on iCloud, Fastmail, Nextcloud, and (limited) Google. | Round-trip create/update/delete works against at least two servers. |
| S3 | Cross-platform secret store and S/MIME key/cert storage. | Store/retrieve works on all OSes, including a headless Linux fallback story. |
| S4 | Accepted: plain text + optional HTML (ADR 0005/0008). | Validate v1 draft round trips, MIME output, RTL, and accessibility. Rich editor evaluation is future work, not a v1 prerequisite. |
| S5 | Plural-capable localization formatter and translator workflow. | Chosen formatter handles plurals in en, ru, ar; resx workflow documented. |
| S6 | Performance: FTS5 and list virtualization at 100k messages. | Targets in section 5 of the product spec are met or revised. |
| S7 | PDF preview backend for ATT-5/ATT-8; PdfLibCore is a candidate, not selected. | Write an ADR with a maintained, explicitly pinned PDFium/native-ABI and Windows/macOS/Linux RID result; malformed/encrypted/large-page fixtures; bounded input/pixel/memory work and crash/timeout-isolation evidence; no document scripts/actions/external fetches; native license inventory; keyboard/localized/a11y viewer prototype. Do not adopt the old default native baseline without this evidence. See [library evaluation](library-evaluation-2026-10-30.md). |

## 3. Risks
- **R1: HTML rendering** is the largest technical risk (webview availability and behavior differ per OS).
- **R2: Google OAuth.** Gmail IMAP/SMTP uses a restricted scope; shipping to the public likely needs Google's app verification and possibly a security assessment. Plan for app-password or per-user client-ID fallback during development.
- **R3: Google calendar/contacts.** CalDAV/CardDAV support for Google accounts is limited, and Google APIs are DEFERRED, so Gmail users may get mail only in v1 unless this is revisited.
- **R4: BusyBee is in-memory only** (verified). Durable work must be built around it (T-10). If this proves heavy, replace it behind an `IJobQueue` interface; keep that interface thin from day one.
- **R5: Attendee free/busy** depends on server support; the UI must show "Unknown" gracefully.
- **R6: Native Magick.NET assets** increase package size and complicate trimming and packaging.
- **R7: Single-file store with blobs** can grow large; needs size reporting, vacuum, and per-file limits.
- **R8: Linux secret service** may be absent (minimal desktops); need a clear fallback.
- **R9: Licensing/distribution.** The application license is proprietary (ADR 0008); dependency license obligations still require review. Distribution, signing, and auto-update remain deferred.
- **R10: Account autoconfiguration.** Provider/ISPDB records can be missing, stale, or unsupported. Bound XML/DNS/network work, require reviewed TLS settings and connection validation, preserve manual setup, and disclose only the domain to ISPDB. Validate redirect/MX behavior and review MPL-2.0 obligations before redistributing upstream files (ADR 0010).

## 4. Open questions for the owner
| # | Question | Recommendation |
|---|---|---|
| Q1 | App name, owner/org, bundle ids | DECIDED: **Waraka**, **Byte 10 / Byte10.com**, `com.byte10.waraka` (ADR 0008). |
| Q2 | License and distribution (stores, signing, auto-update) | Proprietary license selected. Distribution, signing, and auto-update deferred. |
| Q3 | May Outlook/M365 accounts also be added over IMAP, or Graph only? | DECIDED: Graph only for M365 in v1; IMAP for consumer providers. |
| Q4 | Unified inbox across accounts in v1? | DECIDED: Defer; per-account folders first. |
| Q5 | Threaded message view? | DECIDED: Defer unless cheap after M1. |
| Q6 | Keep local copies after server deletion (the "archive" meaning)? | DECIDED: Off by default; per-account setting later. |
| Q7 | Translator workflow and launch languages | DECIDED: English (en-US), Spanish, French and Swahili for launch (ADR 0012). Neutral es/fr/sw resources with Git review. Human reviewers must still be assigned and complete reviewed translations are required. |
| Q8 | Proposed keys marked P in `05-ux-and-keyboard.md` | DECIDED: Approved. |
| Q9 | Rich text compose requirement | DECIDED: Plain text plus optional HTML fallback; rich editing is not required for v1. |
| Q10 | Google accounts: accept mail-only in v1 or fund Google APIs? | DECIDED: Google calendar/contacts APIs remain deferred; revisit after S2. |

## 5. Explicitly deferred (do not build in v1)
Mobile heads; Telegram/WhatsApp/Signal/SMS messaging and channel detection; PGP; Google Calendar/People APIs; SQLite encryption; attachment content search; protocol-level counter-proposals; contact merge/dedupe; telemetry.

## Release sequencing update (2026-10-30)

Owner decision (ADR 0012): Windows x64 ships first; macOS and Linux follow later. S1/S3/S6 and applicable S7 evidence gate each platform release. Cross-platform spike goals remain, but unexecuted macOS/Linux checks do not block the first Windows release. The first release targets Windows 11 x64; the owner’s development PC is the initial S6 reference, with specifications recorded alongside measurements. Radicale and Nextcloud are the selected controlled S2 test servers; hosted-provider priorities remain open. Embedded PDF preview/S7 is deferred beyond the first Windows release; explicit safe external opening covers PDFs initially. No spike is closed by these scope decisions.

Owner follow-up: Linux Radicale transport investigation is deferred. Its optional workflow input preserves reproducibility; Nextcloud remains the active controlled DAV CI server. This does not certify production DAV sync or close S2.


## Current milestone and spike interpretation

M0 foundations are implemented, with native/release evidence still open. M1–M3 have substantial implementations and explicit gaps; none is blanket release-accepted. M4 has a codec foundation only. M5/M6 production functionality is not built; the DAV harness is a spike. M7 has theme/localization/performance/keyboard foundations, not a complete polish/accessibility pass. See the per-ID register for exact status.

S1: 40 synthetic Windows native cases pass, but real newsletters and normal-window lifecycle remain open. S2: controlled Nextcloud/Radicale protocol evidence exists; production DAV is absent and Linux Radicale investigation deferred. S3: secret adapters and Windows software certificates exist; lifecycle/real chains/current trust and later-OS keys remain open. S4: plain-text compose/MIME/drafts exist; full native RTL/a11y/provider acceptance remains. S5: formatter/resources/workflow exist; human launch-language sign-off pending. S6: query/virtualization probes exist; startup target and full workload acceptance remain open. S7 is post-launch and unadopted.

Do not add a second ordered queue here. Next deliveries and all security/query backlog acceptance criteria are in [product spec section 8](01-product-spec.md#8-concrete-next-deliveries).
