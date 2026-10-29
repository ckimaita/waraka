# Mailtree decision register

This register records decisions needed to establish the implementation baseline. Status meanings are defined in `AGENTS.md`.

## Repository baseline

- **Current state:** The repository contains `mailtree.slnx` and `mailtree.vcxproj`, a C++ Visual Studio application scaffold, plus the Mailtree specification documents and visual mocks.
- **Target state:** The product architecture documents describe a C#/.NET 10 and Avalonia solution with projects under `src/` and `tests/`.
- **Decision:** Retire and replace the C++ scaffold with the documented C#/.NET/Avalonia solution.
- **Status:** DECIDED — owner selected the recommended replacement path on 2026-10-28.

## Product and distribution questions

| ID | Question | Status | Recommendation from roadmap |
|---|---|---|---|
| Q1 | App name, owner/organization, and bundle identifiers | PARTIALLY DECIDED | Application: Waraka. Organization: Byte 10 / Byte10.com. Bundle identifiers still need confirmation. |
| Q2 | License, distribution channels, signing, and auto-update | PARTIALLY DECIDED | Proprietary license selected. Distribution, signing, and auto-update are deferred. |
| Q3 | May Outlook/M365 accounts also use IMAP, or Graph only? | DECIDED | Graph only for M365 in v1; IMAP for consumer providers. |
| Q4 | Unified inbox across accounts in v1? | DECIDED | Defer; implement per-account folders first. |
| Q5 | Threaded message view in v1? | DECIDED | Defer unless cheap after M1. |
| Q6 | Keep local copies after server deletion? | DECIDED | Off by default; make configurable later. |
| Q7 | Translator workflow and launch languages | DECIDED | Prove the pipeline with en-US plus 2–3 languages. |
| Q8 | Proposed keyboard keys marked `P` | DECIDED | Approved during M0. |
| Q9 | Rich-text compose requirement | DECIDED | Use plain text plus optional HTML fallback; rich editing is not required for v1. |
| Q10 | Support Google calendar/contacts or mail-only Google accounts in v1? | OPEN | Revisit after spike S2. |

## Technical decisions that require spikes or ADRs

- T-04: MVVM toolkit and SQLite data-access approach — approved direction: CommunityToolkit.Mvvm + Microsoft.Data.Sqlite + thin SQL mapper.
- T-08: License and distribution.
- T-13: CalDAV/CardDAV library or minimal client — evaluate WebDAVClient 3.3.0 as the transport foundation.
- T-15: OS secret-store library and Linux fallback — approved platform-native adapter direction.
- T-20: Cross-platform HTML webview and sanitization host — approved boundary and security policy; package validation remains required.
- T-21: Compose editor implementation — approved plain-text plus optional HTML fallback.
- T-31: Plural-capable localization formatter and translator workflow — approved SmartFormat.NET candidate; workflow documentation remains required.
- S6: FTS5 and list-virtualization performance at 100,000 messages.
