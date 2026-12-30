# Contacts-first implementation batch — 2026-11-01

Owner sequencing: personal email first; Contacts #40 before Calendar #32, with ATT-9/#74 in this batch. Library #72 remains required v1. This report records local continuation after 319df11, not new published CI evidence.

## Implemented

- Mock-guided Contacts list/cards: initials, email/phone subtitles, readable/selectable details, explicit New/Edit, row-based email/phone controls, Copy and Send email through the existing compose window.
- Captured save target, locked list selection during edits, retained fields on validation failure, explicit dirty cancel/discard, ordinary main-window close guard, and waiting for pending contact operations. Busy command-bar mutations are blocked as well as disabled buttons.
- Name/email/phone search, explicit first-200 feedback and a personal-only point lookup so a saved contact remains available even outside the current result slice.
- ATT-9: global Files excludes Sent/Drafts/Junk/Trash roles in count/group/page/search predicates. Explicit message attachments remain accessible; no cached data is deleted. The direction picker is removed, eligible moved/shared occurrences remain, and completed account sync refreshes an active global workspace.
- Named commands and keyboard paths: Ctrl+Alt+A Contacts; Ctrl+N New, F2 Edit, Ctrl+S Save in Contacts. Normal text editing is preserved. Strings use localization resources; new text still requires the existing human translation review.

[ADR 0026](adr/0026-contacts-first-editing-and-attachment-scope.md) records decisions and limits. No new package or migration. Full local quality gate passed: audited restore, Release build, whitespace verification, **333 tests passed / one Linux-only skip** (Core 11, Data 16, Sync 4, Integration 204 passed/1 skipped, UI 98), and Gitleaks history/worktree scans found no leaks. Existing non-gating analyzer warnings remain. There is no fresh remote CI claim for these local changes.

## Remaining

Contact-linked recent mail/files and their navigation remain #40 work, followed by focused native clipboard/file-picker/keyboard review. Calendar polish/exception editing/reminders/ICS follows Contacts; required Library extraction/tabs remain pending. This batch does not deliver contact draft crash recovery, remote address-book sync, richer optional profile fields or later-platform release acceptance. Issue #73 remains in progress until the local change is published/reviewed; implementation is not a pushed revision yet.

## Commit checkpoint

The implementation in this report was committed locally as `f1d4d31` on owner request; it has not been pushed. This supersedes the earlier uncommitted-state note, not the remaining acceptance criteria. CON-6 save-sender Phase 1 is separately Ready; signature parsing is Phase 2.
