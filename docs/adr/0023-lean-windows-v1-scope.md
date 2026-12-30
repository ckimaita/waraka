# ADR 0023: Lean Windows v1 delivery scope

Date: 2026-11-01. Status: DECIDED by owner approval of the five-step scope review.

## Release boundary

Windows 11 x64 only. macOS/Linux native adapters, acceptance and Radicale work do not gate v1. Existing platform code may remain. The newsletter layout corpus/comparison programme is removed as a release gate: accept known rendering limitations using existing sanitization/native lifecycle evidence; future fidelity defects are normal bugs. This does not claim every newsletter renders correctly or waive script/remote-content protections.

V1 includes dependable IMAP/SMTP mail, local Calendar and Contacts, and #72 item-first Library (Files, Links, Codes & bookings, Receipts). Graph/Exchange, CalDAV/CardDAV production sync move post-v1; Calendar/Contacts must disclose local-only status. Existing controlled DAV code is preserved. Account creation must honestly reject unsupported providers rather than pretend Graph support exists.

Calendar scope: local calendars, day/week/month, appointment create/edit/delete, explicit zones, common recurrence/exceptions, persisted reminders, ICS import/export, Library booking-to-event. Contacts: local address book, names/emails/phones/notes, search/edit/delete, compose suggestions and vCard import/export. Tasks/to-dos/notes workspaces, inferred appointment types, travel buffers and advanced availability/free-busy are post-v1. Basic invites may be delivered independently; no advanced invite suite blocks launch.

#72 stays required. Implement a versioned bounded local extraction foundation, then all Library tabs. Common fixture-backed formats, explicit uncertainty and manual correction define coverage, not arbitrary sender understanding. Receipt detection initially uses message text/structured data/templates and attachment filenames/association. PDF text extraction and image OCR move post-v1; general attachment-content search and embedded PDF preview remain deferred. The original file stays primary when present. No previews/URL/provider fetches or cloud OCR.

Virtual search folders #71, YARA/threat-feed integration, general tracking cleanup, broad provider compatibility programmes, exact synthetic performance certification and standalone warning cleanup are post-v1. Copy-time Library tracking stripping remains an optional later setting; do not ship a nonfunctional switch. Keep responsive bounded operations; fix measured user-visible performance defects.

## Essential release floor

Correct account/recipient routing; durable drafts/outbox and uncertain-send handling; confirmed account removal/cancellation; existing HTML/link/attachment protections; bounded untrusted processing, including production image-worker integration; essential Windows S/MIME checks where offered; basic keyboard/accessibility, database upgrade/recovery and a tested Windows install path. No false scanner verdict. Existing launch language decision remains; use focused human review rather than an exhaustive UI-state programme. This ADR does not authorize dropping translations or security controls.

## Delivery order

1. Freeze mail features, run a finite Windows smoke/regression checklist and close/split broad acceptance issues honestly.
2. Build local Calendar/Contacts foundations and usable workflows.
3. Deliver #72 vertically: Library/Files, extraction, Links, Codes/tracking, bookings/Calendar action, Receipts.
4. Finish essential reliability/security gaps alongside those workflows.
5. Run a finite Windows release-candidate pass, fix blockers, package and ship. No release claim until working features and checklist evidence exist.

The canonical product register owns scope/status. Old reports and issue import snapshots are historical; this explicit owner decision supersedes their wider launch gates. Detailed bounded parser/storage choices still need evidence/ADRs; a spike is time-boxed to its implementation decision, not an invitation to expand the release matrix.

CI follows this boundary: default Windows build/tests and secret scanning remain active. Later-platform, Nextcloud/Radicale and broad performance diagnostic jobs are explicit workflow-dispatch options; preserved diagnostics do not become Windows release gates.

## Owner sequencing follow-up — personal email first

Finish the personal Contacts experience before the Calendar UI/completion pass. Contacts #40 is the active product slice; attachment exclusion #73 belongs in the same next batch. Calendar #32/#34 remains required v1 and follows Contacts, alongside the already-required #72 Library delivery. No provider scope or security requirement changes. This explicit owner priority supersedes any earlier Calendar-first interpretation of delivery step 2.
