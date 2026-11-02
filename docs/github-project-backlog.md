# GitHub Projects backlog mapping

Execution board: [Waraka Build](https://github.com/users/ckimaita/projects/2) · Repository: [ckimaita/waraka](https://github.com/ckimaita/waraka). Imported 2026-10-31.

Requirements, scope, per-requirement acceptance and delivery order remain canonical in [the product spec](01-product-spec.md). GitHub Issues hold actionable slices and linked prerequisites; Projects tracks live execution status. This index is an ID/link map, not a competing ordered queue or a live copy of board status.

The import expands CalDAV #1 and CardDAV #2, preserves the existing JMAP #3 proposal, creates separate attachment hardening work, and maps the original 16 spikes; the owner-requested additions below extend coverage to 19 spikes. Completed implementations are not recreated as new features: many issues track their remaining acceptance, and explicitly deferred extensions are labelled separately. No issue was closed or marked In progress by this import.

## Starting point

The active In progress investigation is [S8: attachment handoff policy](https://github.com/ckimaita/waraka/issues/11). It gates [attachment handoff implementation](https://github.com/ckimaita/waraka/issues/20). [S14: exact-runtime query measurements](https://github.com/ckimaita/waraka/issues/17) gates [database tuning](https://github.com/ckimaita/waraka/issues/21). Continue in the order and under the gates in [product spec section 8](01-product-spec.md#8-concrete-next-deliveries); independent controlled validation can proceed without a pending optional corpus or registration.

## Using the board

- Existing status workflow: Backlog → Ready → In progress → In review → Done. Only S8 was imported as Ready; all other work starts in Backlog.
- Priority is a planning recommendation (P1/P2), not a promised schedule; no P0 was invented. Size, Estimate, Iteration and Assignees remain unset.
- Area, Requirement IDs and Target release fields support filtering. Labels distinguish feature, hardening, spike, validation, maintenance, proposal, deferred work and needed decisions/owner input.
- Target release separates First Windows release, Later platforms, Post-launch and Phase undecided. Calendar expansion phase is not silently assigned to launch. Deferred issues stay open but are not instructions to implement them.
- Read the issue checklist and prerequisite links before starting. A spike resolves uncertainty; its completion does not automatically complete the related feature.
- When closing a slice, attach its PR/validation evidence and update the affected canonical requirement or ADR status. A local passing test or CI run is not blanket release approval.
- Preserve issue numbers and existing owner notes. Do not create duplicates when resuming work; search requirement/spike IDs and this map first.
- Keep credentials, mailbox contents and unapproved newsletter/attachment samples out of issues. Registrations, real provider access, external routing/location services, purchases and publication retain their separate approval requirements.

## Original and additional spikes

| Spike | GitHub issue | Area | Requirements |
|---|---|---|---|
| S1 | [#4](https://github.com/ckimaita/waraka/issues/4) — Validate native HTML, newsletters and reader lifecycle | Mail | MAIL-4, SEC-6 |
| S2 | [#5](https://github.com/ckimaita/waraka/issues/5) — Decide production DAV discovery, transport and delta behavior | Providers | ACC-2, CAL-4, CON-5 |
| S3 | [#6](https://github.com/ckimaita/waraka/issues/6) — Validate OS secrets and certificate/key lifecycle | Security | STORE-2, MAIL-9 |
| S4 | [#7](https://github.com/ckimaita/waraka/issues/7) — Validate compose MIME/draft round trips and native editing | Mail | MAIL-6, MAIL-8, KEY-1, KEY-4, I18N-3, I18N-4, MAIL-10 |
| S5 | [#8](https://github.com/ckimaita/waraka/issues/8) — Complete launch-language and locale acceptance | Localization | I18N-1, I18N-2, I18N-3, I18N-4, I18N-5 |
| S6 | [#9](https://github.com/ckimaita/waraka/issues/9) — Validate cold startup, scrolling, memory and workload limits | Performance | PERF-1, NFR-1, NFR-2, NFR-3, STORE-5 |
| S7 | [#10](https://github.com/ckimaita/waraka/issues/10) — Evaluate an isolated PDF preview backend after launch | Attachments | SEC-4, ATT-5 |
| S8 | [#11](https://github.com/ckimaita/waraka/issues/11) — Decide cross-platform attachment handoff and unsafe-launch policy | Security | SEC-1, SEC-5, ATT-7 |
| S9 | [#12](https://github.com/ckimaita/waraka/issues/12) — Select private local malware scanning and verdict lifecycle | Security | SEC-2, SEC-5 |
| S10 | [#13](https://github.com/ckimaita/waraka/issues/13) — Prove image-worker restrictions, budgets and crash recovery | Security | SEC-3, SEC-5, ATT-8 |
| S11 | [#14](https://github.com/ckimaita/waraka/issues/14) — Decide the shared task, to-do and notes model | Calendar | CAL-5, CAL-6, CAL-7, STORE-1 |
| S12 | [#15](https://github.com/ckimaita/waraka/issues/15) — Decide explainable appointment types and accessible entry colors | Calendar | CAL-8 |
| S13 | [#16](https://github.com/ckimaita/waraka/issues/16) — Decide manual travel buffers and dependable leave reminders | Calendar | CAL-9 |
| S14 | [#17](https://github.com/ckimaita/waraka/issues/17) — Measure exact-runtime attachment queries and choose minimal tuning | Performance | PERF-1, MAIL-3, ATT-3, ATT-4 |
| S15 | [#18](https://github.com/ckimaita/waraka/issues/18) — Bound hostile recurrence and custom-time-zone processing | Calendar | CAL-2, CAL-3, CAL-4, INV-1, INV-3 |
| S16 | [#19](https://github.com/ckimaita/waraka/issues/19) — Map Graph/vCard capabilities, ownership and provider boundaries | Providers | ACC-1, ACC-2, CAL-4, CON-2, CON-5, INV-4 |

## Remaining implementation and acceptance slices

| Issue | Work | Requirements |
|---|---|---|
| [#1](https://github.com/ckimaita/waraka/issues/1) | [ACC-2, CAL-4] Implement production CalDAV account setup and sync | ACC-2, CAL-4, NFR-4 |
| [#2](https://github.com/ckimaita/waraka/issues/2) | [ACC-2, CON-5] Implement production CardDAV sync and vCard import/export | ACC-2, CON-2, CON-5, NFR-4 |
| [#20](https://github.com/ckimaita/waraka/issues/20) | [SEC-1, ATT-7] Harden attachment Save/Open handoff on each platform | SEC-1, SEC-5, ATT-7 |
| [#21](https://github.com/ckimaita/waraka/issues/21) | [PERF-1] Apply measured query, index and paging improvements | PERF-1, STORE-3, MAIL-3, ATT-3, ATT-4 |
| [#22](https://github.com/ckimaita/waraka/issues/22) | [ACC-5] Add account-removal confirmation and active-work cancellation | ACC-5, ATT-6, STORE-2 |
| [#23](https://github.com/ckimaita/waraka/issues/23) | [ACC-4] Implement CONDSTORE/QRESYNC deltas and per-account error UX | ACC-4, NFR-4 |
| [#24](https://github.com/ckimaita/waraka/issues/24) | [MAIL-9] Complete certificate lifecycle and current-trust revalidation | MAIL-9, STORE-2 |
| [#25](https://github.com/ckimaita/waraka/issues/25) | [MAIL-6, MAIL-7] Finish Drafts and SMTP provider interoperability | MAIL-6, MAIL-7, MAIL-8, NFR-4 |
| [#26](https://github.com/ckimaita/waraka/issues/26) | [ACC-1] Register Google Desktop OAuth and validate authorized interoperability | ACC-1, ACC-6 |
| [#27](https://github.com/ckimaita/waraka/issues/27) | [ACC-1] Complete remaining consumer IMAP/SMTP OAuth flows | ACC-1 |
| [#28](https://github.com/ckimaita/waraka/issues/28) | [MAIL-1] Present supported provider labels and capability states | MAIL-1, ACC-1 |
| [#29](https://github.com/ckimaita/waraka/issues/29) | [KEY-1, KEY-2] Complete target commands, keyboard paths and first-run help | KEY-1, KEY-2, KEY-3, KEY-4, KEY-5, UX-4 |
| [#30](https://github.com/ckimaita/waraka/issues/30) | [SEC-2] Implement local scan states and content-bound verdicts | SEC-2, SEC-5, ATT-7 |
| [#31](https://github.com/ckimaita/waraka/issues/31) | [SEC-3] Implement the restricted image worker and resource limits | SEC-3, SEC-5, ATT-8 |
| [#32](https://github.com/ckimaita/waraka/issues/32) | [SEC-5] Expand attachment, scanner, origin and worker hostile fixtures | SEC-5, ATT-5, ATT-6, ATT-7, ATT-8 |
| [#33](https://github.com/ckimaita/waraka/issues/33) | [CAL-1–4] Deliver the first usable local Calendar workspace | CAL-1, CAL-2, CAL-3, CAL-4, STORE-1, NFR-4 |
| [#34](https://github.com/ckimaita/waraka/issues/34) | [CAL-2] Add persisted reminders and desktop notifications | CAL-2, CAL-3, NFR-4 |
| [#35](https://github.com/ckimaita/waraka/issues/35) | [CAL-5] Add offline tasks, completion and optional scheduling | CAL-5, STORE-1 |
| [#36](https://github.com/ckimaita/waraka/issues/36) | [CAL-6] Add quick-capture to-dos and ordered checklists | CAL-6, CAL-5 |
| [#37](https://github.com/ckimaita/waraka/issues/37) | [CAL-7] Add Keep-style personal notes and linked checklists | CAL-7, CAL-6, STORE-1 |
| [#38](https://github.com/ckimaita/waraka/issues/38) | [CAL-8] Add entry colors and explainable appointment types | CAL-8, CAL-1 |
| [#39](https://github.com/ckimaita/waraka/issues/39) | [CAL-9] Add manual travel buffers and persisted leave notices | CAL-9, CAL-2, CAL-3 |
| [#40](https://github.com/ckimaita/waraka/issues/40) | [INV-1–5] Implement invite cards, responses, conflicts and availability | INV-1, INV-2, INV-3, INV-4, INV-5 |
| [#41](https://github.com/ckimaita/waraka/issues/41) | [CON-1–4] Build Contacts and contact-linked mail/files | CON-1, CON-2, CON-3, CON-4, STORE-1 |
| [#42](https://github.com/ckimaita/waraka/issues/42) | [ACC-1, CAL-4, CON-5] Implement Graph/MSAL mail, calendars, contacts and free/busy | ACC-1, ACC-2, CAL-4, CON-5, INV-4 |
| [#43](https://github.com/ckimaita/waraka/issues/43) | [UX-4, NFR-5] Complete native keyboard, screen-reader, contrast and scaling acceptance | UX-1, UX-2, UX-3, UX-4, NFR-5, KEY-1, KEY-2, KEY-3, KEY-4, KEY-5, I18N-4, ATT-1, ATT-2, MAIL-10 |
| [#44](https://github.com/ckimaita/waraka/issues/44) | [NFR-4] Complete offline, cache-miss and durable-replay acceptance | NFR-4, ACC-3, ACC-4, MAIL-5, MAIL-6, MAIL-7, ATT-6 |
| [#45](https://github.com/ckimaita/waraka/issues/45) | [REL-1] Close revision-specific release-candidate gates | REL-1, QUAL-1, SEC-6, UX-4, NFR-1, NFR-2, NFR-3, NFR-4, NFR-5 |
| [#46](https://github.com/ckimaita/waraka/issues/46) | [REL-1, STORE-2] Validate macOS and Linux native release support | REL-1, STORE-2, MAIL-9, SEC-1, SEC-2, SEC-3, SEC-6, UX-4 |
| [#47](https://github.com/ckimaita/waraka/issues/47) | [QUAL-1] Reduce maintainability analyzer warnings in focused changes | QUAL-1 |
| [#48](https://github.com/ckimaita/waraka/issues/48) | [UX-3] Persist user-adjusted pane widths across restarts | UX-3 |

## Explicitly deferred and proposed work

[JMAP #3](https://github.com/ckimaita/waraka/issues/3) is an existing owner-created proposal, not an accepted protocol or launch requirement. Its issue asks for scope/capability/ADR decisions before adoption. It does not replace IMAP/SMTP or Graph. No new requirement ID is assigned until scope is accepted.

| Issue | Deferred work | Requirements / source |
|---|---|---|
| [#10](https://github.com/ckimaita/waraka/issues/10) | [S7] Evaluate an isolated PDF preview backend after launch | SEC-4, ATT-5 |
| [#49](https://github.com/ckimaita/waraka/issues/49) | [S2] Revisit the deferred Linux Radicale transport investigation | ACC-2, CAL-4, CON-5 |
| [#50](https://github.com/ckimaita/waraka/issues/50) | [ATT-5, ATT-8] Evaluate preview codecs beyond PNG/JPEG | ATT-5, ATT-8, SEC-3, SEC-5 |
| [#51](https://github.com/ckimaita/waraka/issues/51) | [MAIL-9] Revisit smartcards and hardware-token certificates | MAIL-9, STORE-2 |
| [#52](https://github.com/ckimaita/waraka/issues/52) | [MAIL-1] Revisit a unified inbox across accounts | MAIL-1, ACC-1 |
| [#53](https://github.com/ckimaita/waraka/issues/53) | [MAIL-2] Revisit threaded message grouping | MAIL-2 |
| [#54](https://github.com/ckimaita/waraka/issues/54) | [STORE-4] Add a per-account post-server-deletion retention setting | STORE-4, ATT-6 |
| [#55](https://github.com/ckimaita/waraka/issues/55) | [REL-1] Decide distribution, signing, packaging and auto-update policy | REL-1, QUAL-1 |
| [#56](https://github.com/ckimaita/waraka/issues/56) | Revisit mobile heads and touch layouts outside desktop v1 | UX-1 |
| [#57](https://github.com/ckimaita/waraka/issues/57) | [MAIL-8] Revisit rich or optional HTML compose editing | MAIL-8, MAIL-6 |
| [#58](https://github.com/ckimaita/waraka/issues/58) | [CAL-4, CON-5] Revisit Google Calendar and People APIs | CAL-4, CON-5, ACC-1 |
| [#59](https://github.com/ckimaita/waraka/issues/59) | Revisit PGP support after the S/MIME-first scope | MAIL-9 |
| [#60](https://github.com/ckimaita/waraka/issues/60) | [ATT-4] Revisit searching inside attachment contents | ATT-4, MAIL-3, PERF-1 |
| [#61](https://github.com/ckimaita/waraka/issues/61) | [CON-2] Revisit contact merge and deduplication | CON-2, CON-5 |
| [#62](https://github.com/ckimaita/waraka/issues/62) | [CON-2] Revisit messaging-channel detection and in-app messaging | CON-2 |
| [#63](https://github.com/ckimaita/waraka/issues/63) | [INV-5] Revisit protocol-level meeting counter-proposals | INV-5 |
| [#64](https://github.com/ckimaita/waraka/issues/64) | [STORE-2] Revisit encryption of the local SQLite file | STORE-2 |

Telemetry, built-in AI, a web client and a server product are non-goals, not approved future backlog. No issues were created to adopt them.

## Requirement coverage

This map includes remaining acceptance and deferred extensions, not a claim that every listed requirement is unimplemented. The canonical register determines requirement-level status.

| Requirement | Related execution issues |
|---|---|
| ACC-1 | [#19](https://github.com/ckimaita/waraka/issues/19), [#26](https://github.com/ckimaita/waraka/issues/26), [#27](https://github.com/ckimaita/waraka/issues/27), [#28](https://github.com/ckimaita/waraka/issues/28), [#42](https://github.com/ckimaita/waraka/issues/42), [#52](https://github.com/ckimaita/waraka/issues/52), [#58](https://github.com/ckimaita/waraka/issues/58) |
| ACC-2 | [#5](https://github.com/ckimaita/waraka/issues/5), [#19](https://github.com/ckimaita/waraka/issues/19), [#1](https://github.com/ckimaita/waraka/issues/1), [#2](https://github.com/ckimaita/waraka/issues/2), [#42](https://github.com/ckimaita/waraka/issues/42), [#49](https://github.com/ckimaita/waraka/issues/49) |
| ACC-3 | [#44](https://github.com/ckimaita/waraka/issues/44) |
| ACC-4 | [#23](https://github.com/ckimaita/waraka/issues/23), [#44](https://github.com/ckimaita/waraka/issues/44) |
| ACC-5 | [#22](https://github.com/ckimaita/waraka/issues/22) |
| ACC-6 | [#26](https://github.com/ckimaita/waraka/issues/26) |
| ATT-1 | [#43](https://github.com/ckimaita/waraka/issues/43) |
| ATT-2 | [#43](https://github.com/ckimaita/waraka/issues/43) |
| ATT-3 | [#17](https://github.com/ckimaita/waraka/issues/17), [#21](https://github.com/ckimaita/waraka/issues/21) |
| ATT-4 | [#17](https://github.com/ckimaita/waraka/issues/17), [#21](https://github.com/ckimaita/waraka/issues/21), [#60](https://github.com/ckimaita/waraka/issues/60) |
| ATT-5 | [#10](https://github.com/ckimaita/waraka/issues/10), [#32](https://github.com/ckimaita/waraka/issues/32), [#50](https://github.com/ckimaita/waraka/issues/50) |
| ATT-6 | [#22](https://github.com/ckimaita/waraka/issues/22), [#32](https://github.com/ckimaita/waraka/issues/32), [#44](https://github.com/ckimaita/waraka/issues/44), [#54](https://github.com/ckimaita/waraka/issues/54) |
| ATT-7 | [#11](https://github.com/ckimaita/waraka/issues/11), [#20](https://github.com/ckimaita/waraka/issues/20), [#30](https://github.com/ckimaita/waraka/issues/30), [#32](https://github.com/ckimaita/waraka/issues/32) |
| ATT-8 | [#13](https://github.com/ckimaita/waraka/issues/13), [#31](https://github.com/ckimaita/waraka/issues/31), [#32](https://github.com/ckimaita/waraka/issues/32), [#50](https://github.com/ckimaita/waraka/issues/50) |
| CAL-1 | [#33](https://github.com/ckimaita/waraka/issues/33), [#38](https://github.com/ckimaita/waraka/issues/38) |
| CAL-2 | [#18](https://github.com/ckimaita/waraka/issues/18), [#33](https://github.com/ckimaita/waraka/issues/33), [#34](https://github.com/ckimaita/waraka/issues/34), [#39](https://github.com/ckimaita/waraka/issues/39) |
| CAL-3 | [#18](https://github.com/ckimaita/waraka/issues/18), [#33](https://github.com/ckimaita/waraka/issues/33), [#34](https://github.com/ckimaita/waraka/issues/34), [#39](https://github.com/ckimaita/waraka/issues/39) |
| CAL-4 | [#5](https://github.com/ckimaita/waraka/issues/5), [#18](https://github.com/ckimaita/waraka/issues/18), [#19](https://github.com/ckimaita/waraka/issues/19), [#1](https://github.com/ckimaita/waraka/issues/1), [#33](https://github.com/ckimaita/waraka/issues/33), [#42](https://github.com/ckimaita/waraka/issues/42), [#49](https://github.com/ckimaita/waraka/issues/49), [#58](https://github.com/ckimaita/waraka/issues/58) |
| CAL-5 | [#14](https://github.com/ckimaita/waraka/issues/14), [#35](https://github.com/ckimaita/waraka/issues/35), [#36](https://github.com/ckimaita/waraka/issues/36) |
| CAL-6 | [#14](https://github.com/ckimaita/waraka/issues/14), [#36](https://github.com/ckimaita/waraka/issues/36), [#37](https://github.com/ckimaita/waraka/issues/37) |
| CAL-7 | [#14](https://github.com/ckimaita/waraka/issues/14), [#37](https://github.com/ckimaita/waraka/issues/37) |
| CAL-8 | [#15](https://github.com/ckimaita/waraka/issues/15), [#38](https://github.com/ckimaita/waraka/issues/38) |
| CAL-9 | [#16](https://github.com/ckimaita/waraka/issues/16), [#39](https://github.com/ckimaita/waraka/issues/39) |
| CON-1 | [#41](https://github.com/ckimaita/waraka/issues/41) |
| CON-2 | [#19](https://github.com/ckimaita/waraka/issues/19), [#2](https://github.com/ckimaita/waraka/issues/2), [#41](https://github.com/ckimaita/waraka/issues/41), [#61](https://github.com/ckimaita/waraka/issues/61), [#62](https://github.com/ckimaita/waraka/issues/62) |
| CON-3 | [#41](https://github.com/ckimaita/waraka/issues/41) |
| CON-4 | [#41](https://github.com/ckimaita/waraka/issues/41) |
| CON-5 | [#5](https://github.com/ckimaita/waraka/issues/5), [#19](https://github.com/ckimaita/waraka/issues/19), [#2](https://github.com/ckimaita/waraka/issues/2), [#42](https://github.com/ckimaita/waraka/issues/42), [#49](https://github.com/ckimaita/waraka/issues/49), [#58](https://github.com/ckimaita/waraka/issues/58), [#61](https://github.com/ckimaita/waraka/issues/61) |
| I18N-1 | [#8](https://github.com/ckimaita/waraka/issues/8) |
| I18N-2 | [#8](https://github.com/ckimaita/waraka/issues/8) |
| I18N-3 | [#7](https://github.com/ckimaita/waraka/issues/7), [#8](https://github.com/ckimaita/waraka/issues/8) |
| I18N-4 | [#7](https://github.com/ckimaita/waraka/issues/7), [#8](https://github.com/ckimaita/waraka/issues/8), [#43](https://github.com/ckimaita/waraka/issues/43) |
| I18N-5 | [#8](https://github.com/ckimaita/waraka/issues/8) |
| INV-1 | [#18](https://github.com/ckimaita/waraka/issues/18), [#40](https://github.com/ckimaita/waraka/issues/40) |
| INV-2 | [#40](https://github.com/ckimaita/waraka/issues/40) |
| INV-3 | [#18](https://github.com/ckimaita/waraka/issues/18), [#40](https://github.com/ckimaita/waraka/issues/40) |
| INV-4 | [#19](https://github.com/ckimaita/waraka/issues/19), [#40](https://github.com/ckimaita/waraka/issues/40), [#42](https://github.com/ckimaita/waraka/issues/42) |
| INV-5 | [#40](https://github.com/ckimaita/waraka/issues/40), [#63](https://github.com/ckimaita/waraka/issues/63) |
| KEY-1 | [#7](https://github.com/ckimaita/waraka/issues/7), [#29](https://github.com/ckimaita/waraka/issues/29), [#43](https://github.com/ckimaita/waraka/issues/43) |
| KEY-2 | [#29](https://github.com/ckimaita/waraka/issues/29), [#43](https://github.com/ckimaita/waraka/issues/43) |
| KEY-3 | [#29](https://github.com/ckimaita/waraka/issues/29), [#43](https://github.com/ckimaita/waraka/issues/43) |
| KEY-4 | [#7](https://github.com/ckimaita/waraka/issues/7), [#29](https://github.com/ckimaita/waraka/issues/29), [#43](https://github.com/ckimaita/waraka/issues/43) |
| KEY-5 | [#29](https://github.com/ckimaita/waraka/issues/29), [#43](https://github.com/ckimaita/waraka/issues/43) |
| MAIL-1 | [#28](https://github.com/ckimaita/waraka/issues/28), [#52](https://github.com/ckimaita/waraka/issues/52) |
| MAIL-2 | [#53](https://github.com/ckimaita/waraka/issues/53) |
| MAIL-3 | [#17](https://github.com/ckimaita/waraka/issues/17), [#21](https://github.com/ckimaita/waraka/issues/21), [#60](https://github.com/ckimaita/waraka/issues/60) |
| MAIL-4 | [#4](https://github.com/ckimaita/waraka/issues/4) |
| MAIL-5 | [#44](https://github.com/ckimaita/waraka/issues/44) |
| MAIL-6 | [#7](https://github.com/ckimaita/waraka/issues/7), [#25](https://github.com/ckimaita/waraka/issues/25), [#44](https://github.com/ckimaita/waraka/issues/44), [#57](https://github.com/ckimaita/waraka/issues/57) |
| MAIL-7 | [#25](https://github.com/ckimaita/waraka/issues/25), [#44](https://github.com/ckimaita/waraka/issues/44) |
| MAIL-8 | [#7](https://github.com/ckimaita/waraka/issues/7), [#25](https://github.com/ckimaita/waraka/issues/25), [#57](https://github.com/ckimaita/waraka/issues/57) |
| MAIL-9 | [#6](https://github.com/ckimaita/waraka/issues/6), [#24](https://github.com/ckimaita/waraka/issues/24), [#46](https://github.com/ckimaita/waraka/issues/46), [#51](https://github.com/ckimaita/waraka/issues/51), [#59](https://github.com/ckimaita/waraka/issues/59) |
| MAIL-10 | [#7](https://github.com/ckimaita/waraka/issues/7), [#43](https://github.com/ckimaita/waraka/issues/43) |
| NFR-1 | [#9](https://github.com/ckimaita/waraka/issues/9), [#45](https://github.com/ckimaita/waraka/issues/45) |
| NFR-2 | [#9](https://github.com/ckimaita/waraka/issues/9), [#45](https://github.com/ckimaita/waraka/issues/45) |
| NFR-3 | [#9](https://github.com/ckimaita/waraka/issues/9), [#45](https://github.com/ckimaita/waraka/issues/45) |
| NFR-4 | [#1](https://github.com/ckimaita/waraka/issues/1), [#2](https://github.com/ckimaita/waraka/issues/2), [#23](https://github.com/ckimaita/waraka/issues/23), [#25](https://github.com/ckimaita/waraka/issues/25), [#33](https://github.com/ckimaita/waraka/issues/33), [#34](https://github.com/ckimaita/waraka/issues/34), [#44](https://github.com/ckimaita/waraka/issues/44), [#45](https://github.com/ckimaita/waraka/issues/45) |
| NFR-5 | [#43](https://github.com/ckimaita/waraka/issues/43), [#45](https://github.com/ckimaita/waraka/issues/45) |
| PERF-1 | [#9](https://github.com/ckimaita/waraka/issues/9), [#17](https://github.com/ckimaita/waraka/issues/17), [#21](https://github.com/ckimaita/waraka/issues/21), [#60](https://github.com/ckimaita/waraka/issues/60) |
| QUAL-1 | [#45](https://github.com/ckimaita/waraka/issues/45), [#47](https://github.com/ckimaita/waraka/issues/47), [#55](https://github.com/ckimaita/waraka/issues/55) |
| REL-1 | [#45](https://github.com/ckimaita/waraka/issues/45), [#46](https://github.com/ckimaita/waraka/issues/46), [#55](https://github.com/ckimaita/waraka/issues/55) |
| SEC-1 | [#11](https://github.com/ckimaita/waraka/issues/11), [#20](https://github.com/ckimaita/waraka/issues/20), [#46](https://github.com/ckimaita/waraka/issues/46) |
| SEC-2 | [#12](https://github.com/ckimaita/waraka/issues/12), [#30](https://github.com/ckimaita/waraka/issues/30), [#46](https://github.com/ckimaita/waraka/issues/46) |
| SEC-3 | [#13](https://github.com/ckimaita/waraka/issues/13), [#31](https://github.com/ckimaita/waraka/issues/31), [#46](https://github.com/ckimaita/waraka/issues/46), [#50](https://github.com/ckimaita/waraka/issues/50) |
| SEC-4 | [#10](https://github.com/ckimaita/waraka/issues/10) |
| SEC-5 | [#11](https://github.com/ckimaita/waraka/issues/11), [#12](https://github.com/ckimaita/waraka/issues/12), [#13](https://github.com/ckimaita/waraka/issues/13), [#20](https://github.com/ckimaita/waraka/issues/20), [#30](https://github.com/ckimaita/waraka/issues/30), [#31](https://github.com/ckimaita/waraka/issues/31), [#32](https://github.com/ckimaita/waraka/issues/32), [#50](https://github.com/ckimaita/waraka/issues/50) |
| SEC-6 | [#4](https://github.com/ckimaita/waraka/issues/4), [#45](https://github.com/ckimaita/waraka/issues/45), [#46](https://github.com/ckimaita/waraka/issues/46) |
| STORE-1 | [#14](https://github.com/ckimaita/waraka/issues/14), [#33](https://github.com/ckimaita/waraka/issues/33), [#35](https://github.com/ckimaita/waraka/issues/35), [#37](https://github.com/ckimaita/waraka/issues/37), [#41](https://github.com/ckimaita/waraka/issues/41) |
| STORE-2 | [#6](https://github.com/ckimaita/waraka/issues/6), [#22](https://github.com/ckimaita/waraka/issues/22), [#24](https://github.com/ckimaita/waraka/issues/24), [#46](https://github.com/ckimaita/waraka/issues/46), [#51](https://github.com/ckimaita/waraka/issues/51), [#64](https://github.com/ckimaita/waraka/issues/64) |
| STORE-3 | [#21](https://github.com/ckimaita/waraka/issues/21) |
| STORE-4 | [#54](https://github.com/ckimaita/waraka/issues/54) |
| STORE-5 | [#9](https://github.com/ckimaita/waraka/issues/9) |
| UX-1 | [#43](https://github.com/ckimaita/waraka/issues/43), [#56](https://github.com/ckimaita/waraka/issues/56) |
| UX-2 | [#43](https://github.com/ckimaita/waraka/issues/43) |
| UX-3 | [#43](https://github.com/ckimaita/waraka/issues/43), [#48](https://github.com/ckimaita/waraka/issues/48) |
| UX-4 | [#29](https://github.com/ckimaita/waraka/issues/29), [#43](https://github.com/ckimaita/waraka/issues/43), [#45](https://github.com/ckimaita/waraka/issues/45), [#46](https://github.com/ckimaita/waraka/issues/46) |

## Import verification

Read-back verification on 2026-10-31 confirmed 64 mapped issues (61 new, three existing expanded), all 16 spikes, coverage of all 76 canonical requirement IDs, 17 deferred items, one Ready item (S8) and 63 Backlog items. Each issue is linked once to the private board; requirement/area/release/priority fields, acceptance/dependency links and labels match the mapping. The JMAP title and proposal status were preserved. Size, estimates, iterations and assignees remain unset. Local checks also confirmed unique mapping keys and an acyclic prerequisite graph. No application source changed, so validation was documentation/ID/link and remote read-back checks rather than another application test run.

## Printing and link/rule protection additions (2026-10-31)

Four requirements and three investigations extend the board to 71 issues, covering 80 canonical requirement IDs and S1–S19. All seven additions started in Backlog / Phase undecided; S8 remains next. S9 #12 was subsequently closed as superseded by the YARA decision; its validation remains in S19/#30. These are planned capabilities, not current protection.

| Issue | Requirement/spike | Work |
|---|---|---|
| [#65](https://github.com/ckimaita/waraka/issues/65) | MAIL-11 | Print selected email |
| [#66](https://github.com/ckimaita/waraka/issues/66) | S17, SEC-7 | Evaluate offline link feeds, matching and update policy |
| [#67](https://github.com/ckimaita/waraka/issues/67) | SEC-7 | Add offline link blocklists and allowlists |
| [#68](https://github.com/ckimaita/waraka/issues/68) | S18, SEC-8 | Evaluate safe tracking-parameter stripping |
| [#69](https://github.com/ckimaita/waraka/issues/69) | SEC-8 | Strip tracking parameters from protected links |
| [#70](https://github.com/ckimaita/waraka/issues/70) | S19, SEC-9 | Evaluate YARA and YARA-X with curated rules |
| [#71](https://github.com/ckimaita/waraka/issues/71) | SEC-9 | Integrate curated local rule scanning if the spike supports it |

### Source review and adoption gates

- [URLhaus](https://urlhaus.abuse.ch/api/), [OpenPhish](https://openphish.com/phishing_feeds.html) and [PhishTank](https://www.phishtank.com/api_info.php) are candidate threat feeds. Verify current access, commercial-use and redistribution rights before adoption. URLhaus documents authenticated access and commercial-use restrictions; PhishTank documentation returned HTTP 403 during this review, so its terms remain unverified.
- [EasyList/EasyPrivacy](https://github.com/easylist/easylist) and [Disconnect](https://github.com/disconnectme/disconnect-tracking-protection) are tracker-filter candidates with their own formats/licenses; tracker classification is separate from malware detection. S17 must review usable subsets, attribution and distribution rights. No feed is bundled or fetched by the application yet.
- [ClearURLs rules](https://gitlab.com/ClearURLs/rules/-/raw/master/data.min.json) contain provider patterns, exceptions, raw rewrites and redirects as well as query rules. They are a reference, not an approved executable ruleset. [Firefox's implementation](https://searchfox.org/mozilla-central/source/toolkit/components/antitracking/URLQueryStringStripperListService.sys.mjs) is another reference. S18 must preserve functional links, bound processing and decide licensing/update rights.
- [YARA's official repository](https://github.com/VirusTotal/yara) states that YARA is in maintenance mode and directs users to [YARA-X](https://github.com/VirusTotal/yara-x). S19 compares both; engine licenses do not license third-party rules. YARA direction was subsequently owner-selected in ADR 0018; runtime/binding/ruleset details remain pending, and no dependency is installed.
- Feed/rule updates require an explicit privacy/network-policy decision before implementation. Link matching and cleanup remain local; no message URLs, attachment bytes or reputation-query hashes are uploaded. A list miss or rule no-match is never a guarantee of safety.

YARA local scanning direction is owner-decided in [ADR 0018](adr/0018-yara-scanning-direction.md). S9 [#12](https://github.com/ckimaita/waraka/issues/12) is closed as superseded; its uncompleted behavior/platform validation transfers to S19 [#70](https://github.com/ckimaita/waraka/issues/70) and scanner implementation [#30](https://github.com/ckimaita/waraka/issues/30). This is not implemented protection or completed validation; runtime/binding/ruleset details remain pending.

S8 moved to In progress with [Windows synthetic prototype evidence](s8-windows-handoff-spike-2026-10-31.md). Existing import snapshots above are historical; #11 and #20 remain open/In progress; the Windows app handoff now uses ADR 0019, with package inspection, successful-copy cleanup and wider acceptance still pending.

[ADR 0020](adr/0020-print-release-office-scope-and-leftover-recovery.md) records owner decisions: printing is required for first Windows release; initial Office Open supports verified macro-free .docx/.xlsx/.pptx while legacy/unverified packages stay Save-only; retry owned temporary leftovers at startup, skipping locked files and active instances and excluding saved attachments. Printing, package inspection and startup recovery still need implementation/acceptance; normal shutdown cleanup is already implemented.

## Ready-work implementation update — 2026-11-01

See [execution evidence](ready-work-execution-2026-11-01.md) and [ADR 0021](adr/0021-ready-mail-and-attachment-boundaries.md) for current boundaries, implementation and remaining acceptance. This supersedes earlier statements that Office inspection, owned startup cleanup, printing, provider labels or CONDSTORE/QRESYNC were wholly unimplemented. Windows image isolation is a spike, not production preview integration. Native printer/keyboard, compose IME/accessibility, destination-handler and later-OS gates remain open; real newsletters remain owner-pending. No new dependencies are introduced.

## Search folders / Library split — owner decision 2026-11-01

[#72](https://github.com/ckimaita/waraka/issues/72) covers SF-1 message-first saved search folders only. [#73](https://github.com/ckimaita/waraka/issues/73) covers LIB-1–5: rename Attachments to Library, preserve Files, and ship item-first Links, Codes & bookings, Receipts tabs with a prerequisite versioned local extraction pipeline. One source message can produce multiple items; grouped items preserve source occurrences. S20 gates Library storage/reconciliation, parsing/security and detailed UX decisions. Canonical scope and queued status are in product-spec section 4.13. The 10–16 day estimate applies only to original saved-query/regex scope; Library requires a fresh estimate. Neither story is implemented by this documentation update.

## Owner-approved lean Windows v1 — 2026-11-01

[ADR 0023](adr/0023-lean-windows-v1-scope.md) supersedes broader launch gates. Windows only; accept newsletter fidelity limitations; local Calendar/Contacts; required #73 Library with receipt attachment-text/OCR post-v1. DAV/Graph, later platforms, expanded tasks/notes/travel/free-busy, #72, YARA/feed and broad compatibility/performance campaigns are post-v1. Preserve the essential security/reliability floor. Canonical product-spec section 8 now contains the five-step delivery sequence; no feature is considered implemented by this scope cut.

## Calendar grid / Contacts transfer continuation — 2026-11-01

[ADR 0025](adr/0025-calendar-grids-and-local-vcard-transfer.md) and [execution evidence](calendar-contacts-execution-2026-11-01.md) record culture-aligned day-cell grids/navigation and bounded local vCard import/export. Existing UID/raw columns now round-trip, without a migration or new dependency. Native picker/locale acceptance remains; exception editing, reminders, ICS and #73 remain incomplete. Pushed baseline 721392d has successful Windows CI; subsequent local work is not covered by that remote run.

## Next-batch attachment visibility correction

[#74](https://github.com/ckimaita/waraka/issues/74) — ATT-9: exclude Sent, Drafts, Junk/Spam and Trash occurrences from global Attachments/Library Files. **Ready / P1 / First Windows release**, explicitly scheduled for the next implementation batch. Canonical folder roles, matching query/count/filter scopes, move refresh and preserved message-scoped access are acceptance criteria. This is not yet implemented.

## Current product priority: Contacts before Calendar

Owner clarification: first use is personal email. Finish Contacts #41 usability and mail/compose integration first, with attachment exclusion #74 in the next batch. Calendar #33/#34 follows; Calendar and Library #73 both remain required v1. The canonical sequence is product-spec section 8; no new compatibility or provider campaign is added.

## Contacts-first batch and ATT-9

[ADR 0026](adr/0026-contacts-first-editing-and-attachment-scope.md) and [execution evidence](contacts-first-execution-2026-11-01.md) record the local card/editor workflow, per-address compose/copy, dirty-edit/close guards, search/limit feedback, and global role-scoped attachment exclusions with explicit message access preserved. No migration/dependency is added. Contacts activity remains next; Calendar follows Contacts and #73 remains required. These changes are local, with publication/native review still open.

## Initial save-sender scope — historical, superseded below

[#75](https://github.com/ckimaita/waraka/issues/75) / CON-6: Phase 1 adds a sender-card action to prefill the local contact editor, review duplicates and require explicit Save without losing current edits. Ready/P1, first Windows release, Contacts-first batch. Phase 2 parses already-local signatures for reviewed additional details; its release timing is not assigned and it does not block Phase 1 or authorize external services. The prior implementation batch is committed locally as f1d4d31, not pushed.

## Revised #75 scope and separate signature follow-up

Owner selected both outgoing recipients and filtered incoming senders. [#75](https://github.com/ckimaita/waraka/issues/75) / CON-6 remains Ready/P1 for Windows v1, replacing the prior manual sender action: automatic capture with provenance, bulk/generic filtering, duplicate/correction protection and persistent suppression. Initial outgoing scope is To/Cc after acknowledged submission; no silent historical backfill. [#76](https://github.com/ckimaita/waraka/issues/76) / CON-7 now owns signature suggestions separately (Backlog, phase undecided). Provenance is distinct from ownership/trust; contact creation does not whitelist mail or enable remote content. No implementation is claimed by this scope update.


## Automatic useful-contact capture — 2026-11-01

[ADR 0027](adr/0027-automatic-useful-contact-capture.md) records CON-6/#75 implementation: incoming selected-header classification, acknowledged outgoing To/Cc, bounded durable jobs, provenance/review and origin filters, persistent removal suppression, pause/enable and configurable exact generic-address rules. Schema 7 preserves historical origins as unknown, avoids historical backfill, and records source ownership. This supersedes earlier unimplemented/Ready statements for #75. Signature parsing #76 remains Backlog. Previously local f1d4d31/9582b49 and scope commit 711a100 are now published on master.

Validation: full audited restore, Release build, whitespace gate, **362 passed / one Linux-only skip**, and Gitleaks history/worktree scans passed. Controlled transport, migration and headless checks use fixtures; native Contacts workflow/accessibility and human translations remain open. Next: contact-linked recent mail/files and focused Contacts review, then Calendar and required Library #73. No completion of those later steps is claimed.


## Contact-linked activity and focused review — 2026-11-01

[ADR 0028](adr/0028-contact-linked-local-activity.md): Contacts now shows selected-account recent messages and Files side by side with exact multi-address sender/To/Cc matching, source-message navigation and View all files. Schema 8 indexes senders/recipients and bounded existing cached metadata without fetching mail or creating contacts. Files retain ATT-9 exclusions; selection/account guards reject stale results. Local Windows light/dark and keyboard review found unclear empty panels, now corrected. Native clipboard/pickers and screen-reader acceptance remain open; Contacts #41 is not blanket release-accepted.

Full quality gate: audited restore, Release build, whitespace, **366 tests passed / one Linux-only skip**, Gitleaks history/worktree scans. This supersedes earlier contact-activity-unimplemented statements/counts. Approved steps 1–3 are implemented/published, step 4 has focused review evidence and explicit remaining native checks; Calendar workflows (step 5) and required Library #73 (step 6) remain implementation work. No signature parsing is added.


## Calendar transfer, recurrence and edit safety — 2026-11-01

[ADR 0029](adr/0029-local-calendar-transfer-and-occurrence-editing.md): bounded transactional ICS transfer, preserving event updates, single-occurrence edit/cancel with stable original identity, overlapping moved instances, repeat presets and explicit New/Edit/read-only states are implemented. Unsaved edits survive selection/re-entry and close asks before discard; pending work is awaited. Viewer/event zones are independent. Keyboard defaults: Ctrl+N, F2, Ctrl+S, Ctrl+Shift+I/E. The isolated native review verified navigation/editor layout and led to quieter today styling, toolbar spacing, empty-day feedback and editor focus improvements.

Full quality gate: **374 passed / one Linux-only skip**, audited restore/Release build, whitespace and Gitleaks history/worktree checks. This supersedes earlier claims that ICS/exception UI are wholly absent. Step 5 remains in progress: persisted desktop reminders, remaining Calendar polish and native picker/accessibility acceptance are not complete. Step 6 / Library #73 remains required and unimplemented. Owner selected skipping encrypted messages during extraction, masked codes, a 10-minute likely-expired heuristic and optional clipboard clearing off by default; remaining S20 design/corpus work is still open.


## Persisted Calendar reminder implementation — 2026-11-01

[ADR 0030](adr/0030-persisted-local-calendar-reminders.md) records schema 9, provider-free bounded BusyBee scanning with a persisted cursor, source-fingerprint checks, deduplicated claims/retries/crash uncertainty, Calendar reminder controls/status and generic Windows notification requests. Supported single DISPLAY pre-start minute/hour alarms round-trip in the editor; other imported actions/formats remain inert. No package was added. This supersedes earlier reminder-unimplemented statements, but does not close native visible-delivery/OS-policy acceptance or remaining Calendar visual work.

Full quality gate: **384 passed / one Linux-only skip**, audited restore/Release build, whitespace and Gitleaks history/worktree scans. Existing retry rows survive upgrade and global local jobs need no mail account. Steps 1–3 are published and step 4 has focused review evidence; step 5 has the Calendar transfer/exception/reminder implementation with stated acceptance gaps. Step 6 / Library #73 is next and remains unimplemented pending the S20 spike. Owner Library defaults/quality/retention decisions are recorded in the canonical product spec.


## S15 bounded-input evidence — 2026-11-01

[ADR 0031](adr/0031-bounded-local-calendar-input-subset.md) and the [controlled spike report](spikes/s15-local-calendar-input-2026-11-01.md) define the accepted explicit-file Calendar subset before Library booking integration: linear lexical limits, basic daily/weekly/monthly/yearly recurrence, known Tzdb/Windows zone IDs and unambiguous single-instance exceptions. Unsupported combinatorial rules, VTIMEZONE blocks and malformed/ambiguous resources are refused without modifying the source. Full quality gate: **400 passed / one Linux-only skip**, audited restore/build, whitespace and Gitleaks scans. S15/#18 stays partial: hard containment/native hostile-input acceptance remains in the essential release floor. This is not general calendar interoperability certification.


## S20 Library design snapshot — 2026-11-02

[ADR 0032](adr/0032-item-first-library-extraction-and-reconciliation.md) and the [S20 report](spikes/s20-library-extraction-2026-11-02.md) record the selected bounded design, owner privacy/retention/quality choices and a reusable 39-case synthetic harness. Field-aware synthetic precision/recall is 100% for these fixtures; this is not representative-mail accuracy. Determinism, resource limits, no URL fetching, decimal storage and correction/dismissal retention experiments pass. Full gate: **401 passed / one Linux-only skip**, restore audit/build/whitespace/Gitleaks. Production extraction storage, background jobs and Library tabs remain next; no LIB-1–5 completion is claimed.
