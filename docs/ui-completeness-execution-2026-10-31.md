# UI completeness delivery — 2026-10-31

Current requirements/status are in [the canonical register](01-product-spec.md). This record documents delivery 1 against that register; it is not a second backlog or blanket release approval.

## Delivered behavior

| Area | Implementation / evidence |
|---|---|
| Folder counts | Localized nonzero unread badges; count refresh after queued mail actions; folder selection survives refreshed records and UI selection resets. Folder containers expose name plus unread count rather than record diagnostics |
| Compose identity | Focusable read-only From field shows the draft's originating account name/address. Changing the global account does not change an existing compose session. Restored drafts show their own account; missing accounts do not display another account's identity |
| Attachment metadata | List/grid/sender/details display culture-formatted binary sizes, friendly types and NodaTime short dates/times with zone. Sent entries use a Sent caption; unavailable/zero-sentinel dates and unknown sizes are explicit. MIME type remains available through a tooltip |
| Sender groups | Available header display name plus address, or address fallback; local initials avatar; current-page count plus full account/filter-scoped sender total computed before pagination. Case-normalized group key comes from the same SQLite expression as the count partition. No guessed contact identity or remote avatar fetch |
| Paging/states | Visible range, localized loading/error/empty feedback, disabled navigation boundaries and busy selection. Failed fetches retain the last displayed range rather than relabeling old rows as a new page |
| Keyboard/accessibility | Native folder arrows and grouped-file Enter selection; read-only From supports ordinary text navigation/copy. Localized metadata updates in place on culture changes. Folder/message list automation names use user-facing fields rather than record ToString output |
| Lifecycle | Disposed shells unsubscribe culture, account and command-failure events. A full-suite language-change check exposed the retained-shell subscription; cleanup resolves the cross-session notification failure |

Header display names now flow through the existing messages.from_name column into attachment results. Older cached metadata without a display name uses the address until a later header refresh. Names are untrusted presentation labels, not certificate/identity validation. The stored account identity is read locally; this adds no server queries or content uploads.

No migration, new package, external avatar service, new attachment launcher policy, scanner, database index or Calendar feature is introduced. Sender aggregation is a correctness requirement, not completion of S14/PERF-1 tuning; large-store plan/write-cost work remains queued.

## Validation

- Full local suite: **199 passed, one Linux-specific skip on Windows** (Core 11, Data 9, Sync 4, Integration 112 passed/1 skipped, UI 63).
- Controlled integration fixture has 106 matching files spanning two pages, mixed-case sender addresses, a filtered-out image and a foreign-account file. Sender totals and grouping keys are correct across both pages and exclude foreign/filtered rows. Existing sync regression verifies header display-name persistence.
- Headless fixtures cover light/dark minimum-size folder counts, selection preservation, grouped keyboard selection in en-US/fr/sw/pseudo/RTL, metadata culture refresh, unknown values, DST conversion, immutable/restored compose account identity and failed/loading paging states.
- Release build, audited restore, formatting and redacted history/worktree secret scans pass. Existing non-gating analyzer warnings remain. Logs are ignored local artifacts under `artifacts/ui-completeness-*.log`.
- Windows native synthetic-data review confirmed folder/message automation names, readable sizes/dates/types in list and sender views, page/full sender totals, selected-file details and the retained From identity with fixed compose actions. It does not consume the live mailbox or establish a formal screen-reader certification.

## Keyboard and acceptance limits

Tab/Shift+Tab reaches the From field and grouped file buttons. Use native Up/Down on folder items; Enter/Space selects a grouped file. Existing attachment L/G/B bindings change view; named commands/command palette expose other actions. No unavailable export/expunge/Calendar/Contacts behavior was invented to fill a keymap entry.

The named delivery-1 implementation gaps are closed locally. Full target-keymap work, formal screen-reader/high-contrast/text-scaling review, human translation sign-off and later-platform native/CI validation remain explicit release requirements (KEY-1/2, UX-4, I18N and REL-1). The next implementation slice is S8 / attachment handoff. This delivery does not claim safe scanning or close the native newsletter gate.

API references checked for the existing packages: [Avalonia custom properties](https://docs.avaloniaui.net/docs/custom-controls/defining-properties), [Avalonia MultiBinding](https://docs.avaloniaui.net/docs/data-binding/how-to-bind-multiple-properties), [NodaTime local date/time patterns](https://staging.nodatime.org/3.3.x/userguide/localdatetime-patterns). No dependency version was changed.

## Owner-reported usability follow-up

Implemented the Light/Dark top-bar switch (System remains available in Settings); draggable/keyboard-adjustable attachment filter divider with `att.layout.filters`; theme-aware plain-text colors; and a trusted white/dark-text HTML surface. The host sanitizer now returns a body fragment so sender metadata cannot override host colors. Sender CSS remains forbidden; no CSP relaxation or new dependency.

Windows Application/.NET Runtime crash events showed WebView2 controller initialization aborting during native-host teardown. Mail now stays attached across destination switches, plain/HTML transitions retain the controller, and Go to email loads its target before displaying Mail. Stale controller completion cannot update the current reader, and hidden readers cannot prompt external-link opening. No global exception suppression was added.

Verification: 199 tests passed, one intentional Linux-only skip on Windows (UI 63); native WebView2 40/40 synthetic security/contrast cases passed while alternating Light/Dark and exercising hide/show and plain/HTML transitions. Every case observed body text rgb(32,33,36) on rgb(255,255,255), no script marker and zero loopback remote connections. Evidence: ignored `artifacts/ui-fixes-native-final.json`, `artifacts/ui-fixes-all-tests-native.log`. Initial restricted executions could not use Windows native browser/secret/certificate services or local test sockets; platform-capable reruns passed. Headless shell tests verify the reader remains attached across navigation and the attachment divider responds to keyboard input.

This verifies the observed lifecycle path with controlled fixtures; it does not establish acceptance for every image or the owner's private mailbox, real newsletter layouts, other platforms or formal assistive technology review.

## Reader actions, dates and sender follow-up

MAIL-2/4/5 now expose Archive/Delete/Star-Unstar beside replies, a starred indicator in the list, and a sender card with header-derived name/address/initials. Both sender fields are selectable and have separate named clipboard commands. Empty fields disable their Copy action. Flag bits previously projected only Seen into the reader; all existing flag bits now survive projection, and refresh retains the selected message when possible. Queued/bulk operations and account ownership remain unchanged.

Message index dates use server receipt time when available, otherwise explicitly labelled message Date. The reader displays both. IMAP header fetches request INTERNALDATE, sync persists nullable receipt metadata, and migration 4 preserves historical rows without guessing values or adding a display-only index. Missing receipt metadata is explicit until a header refresh supplies it. NodaTime handles localized formatting and system-zone display.

Owner-permitted inline quick reply is recorded as deferred MAIL-10 in the single-source backlog. It must reuse compose account/thread/draft/S/MIME/outbox safeguards; no lightweight direct-send implementation was introduced.

Regression coverage adds light/dark 1024x768 reader checks for action visibility, sender card/dates, actual clipboard name/address copies and star/unstar selection retention; account-owned persistence/search checks for name, both dates, flag projection and protection from stale sync while unstar is pending; and upgrade preservation including unknown historical receipt times. Evidence: `artifacts/mail-reader-tests-final.log`, `artifacts/mail-reader-ui-tests.log`. Real-provider/native visual and later-platform acceptance remain open.

## Extended mail usability follow-up

Implemented list paperclip/unread/star indicators, bold unread subject/sender and row separators; compact right-aligned received/date values on the subject row with full date/zone tooltips; all eight directional sort options applied before paging. Date sorting/filtering now uses received time with message Date fallback, matching the list. PERF-1/S14 still owns measured production-query/index acceptance.

Added sender copy icons next to name/address, selectable multi-recipient To/Cc fields, and attachment names/sizes plus an account-owned message-scoped workspace. Scoped entry clears unrelated filters and waits for active work through a completion signal. Header/part indexing sets the attachment marker, repairing older cached metadata on refresh. Nothing executes or opens automatically.

Visible-reader opens now mark only the opened message read through the existing durable action service. Hidden readers cannot auto-read. Explicit Mark unread refreshes count and styling and survives body/image/action/sync refresh until reopened. Action versions protect against an older open overwriting a newer explicit action; state-update failure preserves readable content. Sync now exposes the existing account job, disables while queued/running and preserves selection on completion.

Quick reply now implements the owner's simplified MAIL-10 scope: a bounded inline plain-text editor, Send/Discard/Undo, captured account/recipient/thread headers and the durable outbox. No draft/autosave/S/MIME path or automatic quoted original is involved. Failure preserves in-memory text; another message cannot overwrite it, account changes block sending, and Undo cannot overwrite newly typed text. The UI makes the lack of autosave/encryption and restart recovery explicit. The full composer remains unchanged.

The native reader now owns its viewport directly, without a surrounding scroller or an oversized minimum body height. Header/attachment scrolling is bounded so selection, browser input and reply controls remain reachable at 1024×768. Plain text uses selectable text plus bounded link shortcuts (first 64 candidate URLs within 256 KiB), dispatched through `mail.link.open` and the same real-URL confirmation. Fallback timeouts no longer permanently force following messages into text mode.

Native testing uncovered that real href navigation could begin an HTTP request even when cancellation/confirmation was requested. The host guard now rewrites allowed hrefs to random per-document `about:blank` query targets; a host-only map retains the actual allowed URI. Unmapped targets are blocked, real destinations are shown before explicit external opening, and mail scripts remain forbidden. Data-URL link targets were rejected by the Windows engine in the experiment; the adopted about-page form passed confirmation without fetching the destination. This changes the guard contract, not the dependency set or the remote-content default.

Verification evidence: `artifacts/mail-usability-validation.log`, `artifacts/mail-usability-ui-final2.log`, final quality log and `artifacts/reader-usability-native-final.json`. Regression tests cover all sorting directions/receipt fallback, immediate read/unread counts, pending flag protection, visible/hidden reader behavior and failure retention, attachment marker/scoped account ownership/filter races, sender icons/recipients/attachment content, plain-text URL bounds, opaque-link mapping, quick-reply thread/account/outbox/no-autosave/no-S/MIME/error/undo behavior, and minimum-window reply layout. Native checks use synthetic mail and an explicit loopback image server, never private mailbox data. Real newsletters/provider accounts, pointer/screen-reader review and later-OS release acceptance remain open.

Final local quality result for this follow-up: **211 passed, one intentional Linux-only skip on Windows** (Core 11, Data 9, Sync 4, Integration 115 passed/1 skipped, UI 72). Audited restore, Release build, whitespace verification and redacted Gitleaks history/worktree scans pass (`artifacts/mail-usability-quality.log`). Non-gating analyzer warnings remain. The native reader usability report passes all 12 cases (`artifacts/reader-usability-native-final.json`). This is controlled local evidence; no private mailbox actions or remote CI results are claimed.
`artifacts/mail-usability-security-final.json` additionally confirms all 40 existing native sanitizer/host/CSP security/contrast cases pass with zero remote connections after the link-boundary change.

## Quick-reply target and quotation correction

Owner follow-up supersedes the earlier no-quotation behavior: quote the original message and subject. The editor now follows the selected message while open, with separate in-memory buffers keyed by account/message, matching recipient/thread/quote readiness and a send-time selection recheck. Completion/undo operate on the captured buffer rather than whichever message is now displayed. Discard removes the current buffer; no persistence/autosave was added. Protected encrypted quotations remain in full Reply to honor MAIL-9; ordinary quick replies remain plain text without S/MIME processing.

Quotes are prepared on a worker, include the localized subject header and `>` lines, and have a read-only preview below the editor. Existing reply prefixes are retained without duplication. UI/command integration observes message, body and successful-body readiness changes, preventing stale or failed loads from enabling an incorrectly targeted send.

Regression tests include actual shell navigation with an editor already open, per-message unsent text restoration, correct second-message recipient/Reply-To/subject/thread/quote after replying to the first, stale body rejection, an account switch, selection changes during an in-flight enqueue, failure retention, undo isolation and protected quote blocking. `artifacts/quickreply-target-tests-final.log` records 76 passing UI tests. No live mail is sent: shell fixtures use isolated cached bodies without starting background services; enqueue tests use a fake composer.

Quick-reply correction quality evidence: `artifacts/quickreply-target-quality.log` reports **215 tests passed**, one intentional Linux-only skip (UI 76), audited restore/build/whitespace and redacted history/worktree Gitleaks passing. Quote labels are captured in the current UI culture before the worker formats the message text.

## Quick-reply toggle and theme-matched HTML

Owner follow-up supersedes the earlier fixed-white HTML surface. The reader now uses semantic surface/text/accent colors for trusted host attributes and the native background, updating on live theme changes while retaining the native controller. Link and visited-link colors are readable in dark mode; browser color-scheme metadata also matches. No sender CSS, scripts or new permissions are enabled.

Quick reply is a checked toggle using the existing named command. Closing retains in-memory text rather than discarding it and disables hidden Send/Undo actions. Reopening uses the current selection. Regression coverage extends actual shell toggling/buffer preservation and light/dark resource updates; native probes verify computed theme colors, live light/dark transitions, retained-controller behavior, selection, protected link confirmation and explicit image loading. The existing 40-case native security/contrast probe now expects the corresponding light or dark palette.

Theme/toggle validation: `artifacts/reader-theme-quality.log` reports **215 passed, one intentional Linux-only skip**, with audited restore, Release build, whitespace and secret scans passing. `artifacts/reader-theme-native.json` passes all **16 native reader checks**, including live light→dark→light changes without changing the message, computed body/link palette, retained controller, dark-mode text selection and protected-link confirmation. These are controlled Windows fixtures, not fresh remote CI or later-OS acceptance.
`artifacts/reader-theme-security.json` also passes all 40 native sanitizer/host/CSP contrast cases against the corresponding light/dark colors, with zero remote connections.
