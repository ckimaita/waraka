# Finite Windows v1 release checklist

Owner scope: ADR 0023. This is a bounded shipping checklist, not a new compatibility programme. Record revision and evidence for each unchecked item before release.

## Mail freeze

- [x] Existing controlled cache, draft, SMTP, attachment, recipient/account and label/delta regression coverage retained. Previous full gate: 298 passing tests; rerun after workspace changes.
- [x] Newsletter corpus/fidelity gate removed by owner; #4 closed with accepted limitations and existing synthetic native security/lifecycle evidence. Do not claim universal rendering fidelity.
- [ ] Focused Windows smoke: add/test account, Inbox/Sent, select/read/unread, reply/quick reply recipient routing, send/undo/failure review, restart cached mail/drafts and print dialog cancel.
- [ ] Fix concrete mail blockers found by that pass; no new mail feature or broad provider campaign.

## Required product workflows

- [ ] Calendar: local create/edit/delete, day/week/month UI, zones/all-day, common recurrence/exceptions, persisted reminders and ICS import/export.
- [x] Contacts implementation: local CRUD/search/autocomplete and bounded vCard 3.0/4.0 import/export (ADR 0025).
- [ ] Contacts focused native file-picker/import/export workflow acceptance.
- [ ] Library #73: Files preserved; versioned idempotent extraction; Links; Codes/tracking; bookings/Add to calendar; editable Receipts, exact per-currency totals and safe CSV.
- [ ] Clearly state local Calendar/Contacts and extraction format/coverage limits; no URL/provider fetching. Receipt PDF-text/OCR remains post-v1.

## Essential floor

- [ ] Account removal confirms, cancels/drains work and removes owned local data/credentials without repopulation.
- [ ] Production restricted image worker; bounded extraction/recurrence inputs, timeout/cancellation and failure recovery.
- [ ] Current Windows attachment/link/script/remote-content protections and offered S/MIME certificate checks remain functional; no false malware-clean claim.
- [ ] Migration/upgrade/restart and basic keyboard/accessibility/launch-language smoke on the shipped workflows.
- [ ] Installation/upgrade/uninstall tested on Windows 11 x64, relevant CI and final local quality gate pass; record known limitations and release artifact.

No macOS/Linux, newsletter corpus, Graph/DAV, tasks/notes/travel/free-busy, #72, YARA/feeds, exhaustive performance certification or broad native/provider matrix gates this release.
