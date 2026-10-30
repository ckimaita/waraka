# Waraka decision register

This register records decisions needed to establish the implementation baseline. Status meanings are defined in `AGENTS.md`.

## Repository baseline

- **Original state:** The repository began with a C++ Visual Studio scaffold.
- **Current state:** `Mailtree.slnx` contains the C#/.NET 10 and Avalonia projects under `src/` and `tests/`. The C++ scaffold has been replaced. The historical solution name does not change the Waraka product identity.
- **Decision:** Retire and replace the C++ scaffold with the documented C#/.NET/Avalonia solution.
- **Status:** DECIDED — owner selected the recommended replacement path on 2026-10-28.

## Product and distribution questions

| ID | Question | Status | Recommendation from roadmap |
|---|---|---|---|
| Q1 | App name, owner/organization, and bundle identifiers | DECIDED | Waraka. Byte 10 / Byte10.com. Bundle identifier: `com.byte10.waraka` (ADR 0008). |
| Q2 | License, distribution channels, signing, and auto-update | PARTIALLY DECIDED | Proprietary license selected. Distribution, signing, and auto-update are deferred. |
| Q3 | May Outlook/M365 accounts also use IMAP, or Graph only? | DECIDED | Graph only for M365 in v1; IMAP for consumer providers. |
| Q4 | Unified inbox across accounts in v1? | DECIDED | Defer; implement per-account folders first. |
| Q5 | Threaded message view in v1? | DECIDED | Defer unless cheap after M1. |
| Q6 | Keep local copies after server deletion? | DECIDED | Off by default; make configurable later. |
| Q7 | Translator workflow and launch languages | DECIDED | Prove the pipeline with en-US plus 2–3 languages. |
| Q8 | Proposed keyboard keys marked `P` | DECIDED | Approved during M0. |
| Q9 | Rich-text compose requirement | DECIDED | Use plain text plus optional HTML fallback; rich editing is not required for v1. |
| Q10 | Support Google calendar/contacts or mail-only Google accounts in v1? | DECIDED | Google Calendar/People APIs remain deferred; revisit DAV coverage after S2. |

## Technical decisions that require spikes or ADRs

- T-24 / ACC-6: **DECIDED** — the owner requested Thunderbird-compatible provider autoconfig and ISPDB. ADRs 0010/0011 record the implemented discovery/review flow, domain-only network exception and remaining validation. DnsClient and an offline Public Suffix List are pinned; no ISPDB snapshot is bundled.
- ADR 0011: **DEFAULT** implementation details for account/mirror setup, Gmail PKCE/refresh, durable mail actions, attachment transfer/browsing/raster thumbnails and protected editing shortcuts. Three-platform/native/provider acceptance remains separate from implementation.

- T-04: MVVM toolkit and SQLite data-access approach — approved direction: CommunityToolkit.Mvvm + Microsoft.Data.Sqlite + thin SQL mapper.
- T-08: Proprietary license selected; distribution, signing, and auto-update deferred.
- T-13: CalDAV/CardDAV library or minimal client — evaluate WebDAVClient 3.3.0 as the transport foundation.
- T-15: OS secret-store library and Linux fallback — approved platform-native adapter direction.
- T-20: Cross-platform HTML webview and sanitization host — approved boundary and security policy; package validation remains required.
- T-25 / S7: PDF preview backend remains **OPEN**. PdfLibCore is a rendering-spike candidate only. The [2026-10-30 library evaluation](library-evaluation-2026-10-30.md) leaves OutSystems/WebView and AvaloniaCalendarView out of the active dependency plan; existing WebView/calendar decisions stand.
- T-21: Compose editor implementation — approved plain-text plus optional HTML fallback.
- T-31: Plural-capable localization formatter and translator workflow — approved SmartFormat.NET candidate; workflow documentation remains required.
- S6: FTS5 and list-virtualization performance at 100,000 messages.
