# UI, index and attachment security review — 2026-10-30

Historical/revision-specific evidence. Current requirements, backlog, status and ordering are maintained only in [the product register](01-product-spec.md#7-current-implementation-and-acceptance-register); later entries supersede earlier observations in this record.

Baseline: commit 4808e99. This is a code/query review and implementation plan, not a claim that the proposed changes have shipped.

## Owner direction: UI and themes

The owner requests using `mocks/New-UI.html` as a structural and visual guide, preserving features absent from that mock, and supporting both light and dark themes. This supersedes the previous dark-theme deferral. Avalonia/Fluent, desktop scope and the 1024×768 logical-pixel minimum remain in force.

Adopt the top application navigation, clearer pane hierarchy, restrained indigo/blue accents, rounded controls, compact message rows, and prominent Attachments workspace. Keep accounts, sync/error states, command bar/help, keyboard navigation, localization, S/MIME, draft recovery, mirror policies, and both adjustable splitters. Unimplemented Calendar/Contacts features must not become misleading working-looking controls. The mock's mobile simulator, sample identities, simulated OS controls, CDN JavaScript/fonts and .NET 9 title are not application requirements or production assets.

Implementation sequence:

1. Inventory commands and feature surfaces before rearrangement. Build a screen/action parity checklist against the current app.
2. Replace the single light token set with semantic Light/Dark resources and Fluent palettes. Add persisted System/Light/Dark preference and a localized named theme command. Follow OS appearance in System mode. Audit literal colors and all dialogs, overlays, focus/selection, disabled states and thumbnails.
3. Reshape the shell and Mail/Attachments views in small changes, retaining virtualization, responsive layouts and adjustable panes. Use local assets and platform window chrome.
4. Theme the reader's surrounding chrome and plain-text output. Preserve authored email colors by default; avoid blanket inversion of HTML content and do not weaken sanitization to implement theming.
5. Verify both themes, keyboard paths, contrast, scaling, localization expansion, high contrast and minimum-size layouts. Compare screenshots with the guide for hierarchy, not pixel equality. Theme switching must not reset compose data, selection or pane sizes.

Current code explicitly requests Light; ThemeTokens contains one palette and some literal brush colors. Dark mode is not implemented simply by adding a toggle.

## Database evidence

Existing indexes include messages(folder_id,date_utc DESC), messages(from_addr), unique messages(folder_id,server_id), attachments(message_id,part_id), attachments(received_utc DESC), attachments(sender_addr,received_utc DESC), and attachments(type_group,received_utc DESC). Primary-key lookups join an attachment back to its message/folder efficiently. Sender is also copied onto attachment metadata for the by-sender view.

A read-only probe used the existing isolated synthetic fixture (100,000 messages, 25,000 attachment metadata rows), Python SQLite 3.50.4, twelve executions with the first two excluded. No user mailbox was read or changed. Results are warm SQL-only medians, not application UI latency or proof of production-scale performance:

| Operation | Median | Query-plan finding |
|---|---:|---|
| Attachments of one message | 0.005 ms | Covering message/part index lookup |
| Newest 100 attachment IDs | 29.945 ms | Folder/message/attachment index traversal, temporary sort |
| Sender-filtered newest 100 IDs | 30.772 ms | Same traversal/sort; sender index not used |
| Sender-filtered count | 34.175 ms | Traverses account messages and attachment metadata |
| Filename substring search | 34.675 ms | Account traversal plus substring evaluation and temporary sort |

The probe selects IDs rather than full presentation records, has a limited synthetic distribution and uses a different SQLite host from Microsoft.Data.Sqlite. Reproduce with the application's exact queries/runtime before setting a latency budget. Query plans and timings are in ignored `artifacts/index-review-2026-10-30.json`.

Concrete gaps in AttachmentRepository.QueryAsync:

- Sender filtering/group ordering uses COLLATE NOCASE, but the sender index uses the column's default BINARY collation. Align the intended comparison and index collation; do not assume the current index supports the filter.
- Every page executes a separate full matching count before fetching rows.
- Filename search uses instr(lower(filename),lower(search)); an ordinary filename B-tree will not make arbitrary substring matching a seek. Even an empty search runs that expression today.
- OFFSET pagination gets more expensive deeper into the result set.
- Account ownership is reached through message/folder joins rather than an account-leading attachment index. Single-account synthetic data does not establish behavior for many accounts or skewed senders.

Implement a query-plan/performance test matrix first: account sizes and skew, sender/type/direction/date/size filters, grouping, filename search, first/deep pages, counts, and concurrent sync writes. Include attachment-to-message navigation and account isolation. Then add a forward migration with measured composite/partial indexes (including NOCASE sender plus date/id and non-inline predicates where useful), remove empty-search work, and use stable date/id keyset pagination for sequential browsing. Evaluate account-scoped attachment denormalization only if the joins remain a measured bottleneck; it requires ownership/backfill/integrity tests. Optimize count scheduling/cancellation/caching without showing stale counts as exact. Any filename FTS/trigram design must preserve current substring semantics; attachment-content search remains deferred. Measure write cost and database size as well as reads.

## Receiving malicious content

Receiving/storing bytes is different from parsing a preview or opening a file. The current client reduces automatic execution but is not an antivirus product and cannot label arbitrary received files safe.

| Surface | Implemented protection | Remaining exposure |
|---|---|---|
| HTML mail | Mandatory sanitizer at view boundary, CSP, scripts/frames/active content removed, remote resources blocked by default; 40 synthetic Windows native cases passed | Native browser/MIME/parser vulnerabilities, untested real-newsletter layouts and normal-window lifecycle; no universal hostile-input guarantee |
| PNG/JPEG attachment previews | MIME/signature agreement, 10 MiB input, dimensions ≤8192, ≤12M pixels, first frame, resource limits and stripped 256px output | Native decoding runs in the app process; cancellation is checked around native work, not a hard kill/CPU timeout. Cached images may be thumbnailed while browsing |
| PDF/Office/archive/script attachments | No embedded PDF/Office viewer, no automatic execution or archive extraction; bounded download and sanitized filenames | Explicit Open can launch any extension through the OS after a generic warning; the external application controls macros, PDF actions and subsequent execution |
| Save/Open handoff | Explicit actions, temporary open directory and account-owned retrieval | No application-integrated antivirus result, no IAttachmentExecute/Mark-of-the-Web integration, no executable/script/shortcut block policy or quarantine model |

S/MIME authenticity/confidentiality does not prove an attachment is benign. An encrypted malicious attachment must be assessed after decryption; server-side scanning may not see it. MIME type, filename extension and a clean scan are also not guarantees.

### Recommended hardening order

1. Centralize Save/Open policy behind a Core interface with a Windows adapter, removing direct launch responsibility from the view. Block direct launching of executables, installers, scripts, shortcuts, URL/link files and active HTML/SVG; allow explicit Save with origin marking and a specific warning. Evaluate filename, declared MIME and detected signature, including mismatches and disguised/double extensions. Do not execute archives or extract them automatically.
2. Stage exports privately, integrate Windows Attachment Execution Services (IAttachmentExecute), preserve Internet-origin evidence for saved and temporary-open files, and honor policy/validation failures before launch. Windows documents that Save may invoke virus/trust services and may alter/delete a file; check results and file existence. This is not guaranteed AV coverage. Define behavior for non-NTFS/removable/network destinations that cannot preserve origin evidence.
3. Add an explicit local-scanner boundary with separate blocked, checked-with-no-detection, unavailable, failed and unscannable states. Do not equate unavailable with clean. Bind any verdict to content hash, scanner/version and scan time; invalidate appropriately. Never log filenames/addresses/content. Do not introduce cloud uploads; document that the user's independently configured antivirus may have its own cloud/sample-submission policy. Password-encrypted archives and unsupported files remain visibly unscannable.
4. Move native image parsing into a constrained worker process, with no network, minimal filesystem access, strict allowed decoders/delegates, bounded input/output/concurrency, memory/CPU limits and killable wall timeout. A worker process alone is crash isolation, not a sandbox: validate actual Windows restrictions. Treat inline CID/browser image decoding separately. Future PDF preview must satisfy the existing S7 isolation/security spike before adoption.
5. Add controlled EICAR scanner tests and benign fixtures for scripts, shortcuts, macro document types, misleading extensions, encrypted archives, malformed/oversized images, scan failure/unavailability, origin-marking failure and worker crash/timeout. Assert that blocked paths never invoke the launcher. Keep dependency/native runtime auditing current.

Windows APIs and local scanning are defense layers, not a replacement for current OS/viewer security updates or a promise of malware detection. Preserve the project's no-content-upload policy.

## Proposed execution order

1. Attachment export/launch policy and Windows origin handling first, because external Open is the largest immediate gap.
2. Query-plan tests and measured index/query migration, keeping ownership guarantees.
3. Light/Dark tokens and theme preference, then mock-guided shell/Mail/Attachments redesign with feature parity.
4. Local scanner integration and constrained decode worker; retain the PDF-preview deferral pending S7.
5. Update release acceptance evidence after tests and native validation; continue Calendar/DAV/Contacts independently of this assessment.

Sources: [Windows IAttachmentExecute::Save](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-iattachmentexecute-save), [ImageMagick security policy](https://imagemagick.org/security-policy/), [SQLite query planning](https://www.sqlite.org/queryplanner.html), [SQLite EXPLAIN QUERY PLAN](https://www.sqlite.org/eqp.html).
