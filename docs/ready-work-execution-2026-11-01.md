# Ready work execution — 2026-11-01

Implementation and local evidence; this does not close native or owner-dependent acceptance gates.

| Issue | Implemented / evidence | Remaining |
|---|---|---|
| #11 / #19 S8, ATT-7, SEC-1 | Checked Windows Save/Open boundary; killable native trust worker; conservative bounded modern Office inspection; private tracked session copies; exit cleanup and owned startup recovery; hostile package, ownership, lock and policy regression tests | Native handler/UI and destination-filesystem matrix, account-removal lifecycle acceptance, macOS/Linux adapters; YARA integration is separate |
| #43 NFR-4 | Empty cached bodies distinguished from cache misses; durable replay/reopen tests; uncertain SMTP delivery never automatically resent; delta checkpoint failure/reopen/policy-change tests | Broader native process-restart/cancellation/mirror acceptance; future Calendar/Contacts |
| #4 S1 | Ten real Windows reader detach/reattach/navigation-close cycles passed in alternating themes | Approved real-newsletter corpus remains owner-pending; later-OS and accessibility acceptance |
| #7 / #24 S4, drafts/SMTP | Controlled TLS Unicode/recipient/attachment/reply MIME round trips; create, reopen, replace and delete server drafts without expunge; encrypted-to-self draft is ciphertext on the server and decrypts on reopen | Native RTL/IME/screen-reader acceptance and authorized live provider checks |
| #12 S10 | Real AppContainer/Job Object synthetic restriction and recovery evidence ([report](s10-windows-image-isolation-spike-2026-11-01.md)) | Production worker #30 is still backlog; codec/CID/deployment and later-OS restrictions remain |
| #22 ACC-4 | CONDSTORE/QRESYNC checkpoint/delta path, fallback, deletion reconciliation, VANISHED IDLE wakeups; account-specific localized error/status UX and persisted classified problems | Live-server corner cases and native status/error acceptance; full UID search remains in delta mode |
| #27 MAIL-1 | Capability-gated Gmail label metadata, migration 5, account-scoped repository projections and selectable reader presentation | Live Gmail validation; no assumption that generic IMAP folders are labels |
| #64 MAIL-11 | Captured sanitized message/header print preview, mail.print / Ctrl+P command, native dialog request, private browser profile; native seven-page in-memory PDF, zero remote-image trap requests | Physical/native dialog cancellation/failure, keyboard focus inside native browser, visual glyph/layout and later-platform acceptance |

Native reports: `artifacts/native-print-report.json` (7 pages, 64,502 bytes, no remote requests); `artifacts/reader-lifecycle-report.json` (10 cycles); `artifacts/s10-appcontainer-probe.json` (all fixture assertions passed). These ignored artifacts are reproducible using explicit synthetic probe modes; no real mailbox content is included.

## Next acceptance work

1. Finish Windows attachment destination/handler and account-removal lifecycle tests, including locked leftovers and protection failures. Keep macOS/Linux native enforcement gated for their releases.
2. Exercise native Print dialog cancellation, failed/unavailable printers and keyboard routing while the native reader has focus. Confirm multilingual output visually. The in-memory PDF probe submits no print job.
3. Exercise compose RTL/IME and assistive technology on Windows. Keep the real newsletter corpus pending until supplied.
4. Run CI on this revision when publication is authorized; record actual platform results. Controlled providers remain the approved test approach; Google registration remains unavailable.
5. Schedule production image-worker integration separately from the successful Windows isolation spike. Do not advertise sandboxed production decoding or a YARA verdict yet.

Implementation choices and limits are in [ADR 0021](adr/0021-ready-mail-and-attachment-boundaries.md). The complete local quality gate passed: audited restore, Release build, whitespace verification, 298 tests passed (Core 11, Data 9, Sync 4, Integration 192, UI 82), one Linux-specific test skipped on Windows, and Gitleaks 8.30.1 history/worktree scans found no leaks. Existing non-gating analyzer warnings remain; this is local evidence, not fresh cross-platform CI.
