# Lean Windows v1 execution checkpoint — 2026-11-01

Scope: owner-approved five-step plan in ADR 0023. This checkpoint is not completion of the entire plan or release approval.

## Completed in this slice

- Recorded Windows-only release boundary; local Calendar/Contacts; required Library #72; post-v1 DAV/Graph, later platforms, expanded Calendar workspaces, #71, receipt OCR/text parsing, YARA/feeds and broad certification campaigns.
- Closed #4 with owner-accepted newsletter rendering limitations, preserving existing sanitizer/lifecycle protections and evidence. Updated issue scope notes and release fields so deferred work is excluded from the first-release queue. CI defaults to Windows tests plus secret checks; later-platform, Nextcloud/Radicale and broad performance runs remain explicit manual diagnostics. No fresh remote CI is claimed.
- Added Core local Calendar/Contacts store contracts and transactional SQLite repositories. Migration 6 marks new personal contacts explicitly, preserving historical unowned rows and existing account boundaries. No new dependencies.
- Enabled real local Contacts and Calendar pages in the production host. Contacts supports multiple emails/phones, notes, name/email search, CRUD with confirmed deletion and personal compose suggestions. Calendar supports a first bounded day/week/month-range agenda and appointment create/edit/delete-series workflow, explicit IANA zones, all-day dates and common recurrence through the existing codec. These are initial usable workflows, not the complete Calendar design.
- Added named commands, accessible fields, local-only notices and keyboard entry: Ctrl+Alt+C Calendar, Ctrl+Alt+A Contacts. Existing light/dark resources/localization are used; new text still needs the focused human translation pass.

## Verification

Complete local gate passed: audited restore, Release build, whitespace verification, **307 tests passed / one Linux-only skip** (Core 11, Data 12, Sync 4, Integration 193 passed/1 skipped, UI 87), Gitleaks 8.30.1 history and worktree scans with no leaks. Non-gating analyzer warnings remain. No current remote CI claim.

New tests cover populated migration preservation, local ownership boundaries, reopen/edit/delete, personal autocomplete, zone/wall-time/recurrence preservation, invalid input, delete confirmation, accessible Contacts fields/commands and actual production-host page composition without a mail account. A test-only host/dispatcher teardown order initially stalled; matching the existing headless host lifetime fixed it, and the final full suite passes. No existing mailbox/profile was used for these tests.

## Five-step status and next work

1. **Mail freeze / bounded pass — partial:** regression gate passes and newsletter programme is closed. Focused native account/read/reply/send/restart/print smoke and concrete defects remain on the finite checklist. No new mail feature is scheduled.
2. **Calendar/Contacts — in progress (#32/#41):** finish proper Calendar grids/navigation and exception editing, persisted reminders (#33), ICS and vCard import/export, and focused UI acceptance. Current agenda ranges are not completed month/week grids. Imported exception sets are refused by the first reconstruction editor to avoid data loss.
3. **Library #72 — required, not started:** deliver its versioned bounded local extraction first, preserving corrections/dismissals; then Files/Links, Codes/tracking, bookings/Calendar action, and Receipts/totals/CSV. Support common fixture-backed formats. Receipt attachment text/OCR is post-v1. Nothing about the scope cut marks extraction implemented.
4. **Essential floor — partial:** existing handoff/offline/compose protections remain. Account-removal cancellation/draining, production image-worker integration, offered Windows certificate checks and focused shipped-workflow accessibility/recovery remain concrete work.
5. **Release candidate — pending:** installation/upgrade and actual candidate checklist; no shipment until required workflows and essential floor pass.

Use [finite Windows checklist](windows-v1-release-checklist.md) and product-spec section 8 as the bounded queue. Historical broad acceptance checklists no longer override ADR 0023. Implementation is local/uncommitted; no push or release occurred.

CI matrix expression reference: [GitHub expression/fromJSON documentation](https://docs.github.com/en/actions/reference/workflows-and-actions/expressions#fromjson). Existing dependencies/actions remain pinned as before; no scanner is disabled.
