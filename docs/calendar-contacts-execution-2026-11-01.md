# Calendar / Contacts continuation — 2026-11-01

Baseline commit [721392d](https://github.com/ckimaita/waraka/commit/721392d15ef479f9ad129cd845c4755f6c54f3cd) was committed and pushed as requested. Its [Windows validation run](https://github.com/ckimaita/waraka/actions/runs/41366688143) completed successfully. The continuation below is a separate change after that baseline; do not attribute its checks to the baseline remote revision.

## Implemented after the push

- Calendar day/week/month day-cell grids, culture-aligned weeks, month heading, adjacent days/today highlighting, previous/next/today/direct-date navigation, appointment selection and localized viewer/event-zone captions.
- Half-open multi-day/all-day membership; changing appointment selection cancels deletion confirmation. Whole-series edit/delete remains explicit; no drag/drop/hour-axis or exception-editor claim.
- Native Contacts Import/Export commands with background UTF-8 vCard 3.0/4.0 processing, size/card/line/property limits, transactional import, duplicate UID skipping without overwriting edits, stable UID-less repeat identity and overflow-aware filtered export.
- Existing UID/raw vCard columns now round-trip through Core DTOs. Unknown properties/source version/unchanged labels are retained; no network/media fetch or new dependency/schema migration.
- Tests for culture-aware navigation, midnight membership, actual month layout in both themes at 1024×768, bounded vCard parsing/Unicode/folding, incomplete-date culture switching, atomic repeat-safe import (including database failure mid-batch rollback) and production-host transfer round trips.

Implementation limits and standards evidence: [ADR 0025](adr/0025-calendar-grids-and-local-vcard-transfer.md). A focused native calendar/file-picker and human translation pass remains. The full local quality gate passed: audited restore, Release build, whitespace verification, **324 passing tests / one Linux-only skip** (Core 11, Data 14, Sync 4, Integration 204 passed/1 skipped, UI 91), and Gitleaks history/worktree scans with no leaks. Existing non-gating analyzer warnings remain. The successful baseline CI run does not validate this continuation; its own remote result must be recorded separately.

## Remaining v1 work

Calendar exception editing, persisted reminders/notifications and ICS import/export; focused Contacts workflow acceptance and optional detail polish; required Library #73 extraction/tabs; essential account-removal/image-worker/certificate gaps; final finite Windows release checklist. No later-platform or newsletter campaign is reintroduced.
