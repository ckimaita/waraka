# Library presentation stories

Status: presentation implementation is in progress. The parent [Library story #72](https://github.com/ckimaita/waraka/issues/72) remains the canonical capability; these five stories split presentation work into reviewable slices. The S20 production extractor is available, but these stories do not claim representative-mail accuracy or blanket LIB-1–5 acceptance. Current pass adds the Library navigation/tabs while retaining Files, item detail/actions/source navigation, receipt filters/edit/export, and reader code chip/navigation. It is not yet acceptance-complete.

### Current implementation snapshot (2026-12-30, latest local pass)

- **LIB-UI1:** Implemented shell, localized tabs, named tab commands, no-account guidance, local-only/extraction-pending explanation, and clearing cached Library items when the active account changes. Headless tests cover no-account query suppression and account invalidation. Files controls remain in the original view. Layout validation at 1024×768/narrow sizes and an explicit full Files regression pass remain before closure.
- **LIB-UI2:** Query pagination now selects one representative per normalized destination group and counts distinct groups; the view explains hidden-link categories. Search/domain/sender/date filtering, protected open, copy and source navigation are present. A new Data test for duplicate destinations across pages and an older sender-matching occurrence currently fails in the repository query path (NULL data at query row ordinal 2); do not close #94 until fixed and passing.
- **LIB-UI3:** Category filters, masked codes, explicit copy/reveal, source navigation, reader code chip, booking detail fields and the ten-minute likely-expired label are implemented. Carrier validation, preference UI/clipboard ownership cleanup and Add to Calendar remain.
- **LIB-UI4:** First pass implemented for merchant/date/year/amount/currency filters, receipt edits, reviewed correction persistence, currency totals and multi-page UTF-8 CSV export. Attachment association/open handoff from receipt details and user-facing uncertainty/date presentation need completion and verification; mark this story in progress.
- **LIB-UI5:** Reader code chip, Library entry and exact-source navigation are implemented. Message-level all-item summaries and consistent cross-tab item editing/review coverage remain; mark this story in progress.
- Verification: `App.UI.HeadlessTests` **109 passed**. `App.Data.Tests` currently has **31 passing and 1 failing**: the new #94 duplicate/filter pagination test exposed a NULL handling bug in `ExtractionRepository.QueryAsync`. Existing analyzer warnings remain. No full story acceptance or representative-mail quality claim is made. GitHub CLI was checked; its saved token is invalid and API connectivity is blocked, so hosted issue status was not changed. Changes are left uncommitted for owner review/commit.

## 1. LIB-UI1 — [Build the Library shell and preserve Files](https://github.com/ckimaita/waraka/issues/93)

The desktop navigation is named Library and the old Attachments experience remains available as the Files tab. This story lays down the shared tab and query shell used by the other Library stories.

### Acceptance criteria

- [ ] Rename the rail label to Library in all launch locales; keep the existing Attachments command/route compatible while migrating labels.
- [ ] Show Files, Links, Codes & bookings, and Receipts tabs with keyboard focus, selected state, and automation names.
- [ ] Keep current Files list/grid/grouping, filters, pagination, preview, message/contact scopes, Save/Open protection and navigation behavior intact.
- [ ] Add shared account-aware loading, empty, offline/partial, extraction-pending, error and no-account states. Explain that only locally stored message bodies can be extracted; never trigger a body download from a Library query.
- [ ] Switching tabs/account or returning from source mail cannot apply stale selections or show another account’s items.
- [ ] Light/dark, minimum 1024×768 and narrow layout remain readable; strings use localization and actions have named commands. Headless coverage protects existing Files behavior and tab selection.

### Dependencies

- Existing Files behavior, Library service registration, localization and account-aware navigation.

## 2. LIB-UI2 — [Present links as first-class Library items](https://github.com/ckimaita/waraka/issues/94)

Implement the Links tab over LIB-1 storage/query behavior. The link item leads; email source occurrences are secondary.

### Acceptance criteria

- [ ] Present each normalized destination once with visible/title text, actual host, mismatch warning, occurrence count and newest source; expand all source occurrences without losing account scope.
- [ ] Search and filter by domain, sender and date. “Show all” reveals unsubscribe, tracking-redirect, social-footer and bulk-mail entries with a localized explanation of the classification.
- [ ] Copy destination; tracking-parameter stripping follows the stored setting and is off by default. Copy never mutates stored/source URLs.
- [ ] Open only after the existing protected-link confirmation shows the destination. Do not fetch, resolve redirects or preview destinations.
- [ ] Go to email opens the exact source message/account. Multiple links from one message remain distinct when their destinations differ.
- [ ] Keyboard, accessibility, localization, paging and stale-account/selection tests cover results, expansion and actions.

### Dependencies

- LIB-UI1 and LIB-1–5 parent #72; the relevant extracted-kind/query behavior and previous presentation story. 

## 3. LIB-UI3 — [Present verification codes, shipping and bookings](https://github.com/ckimaita/waraka/issues/95)

Implement Codes & bookings over local extracted items without exposing secret values by default.

### Acceptance criteria

- [ ] Provide All, Verification, Shipping and Bookings filters with type-specific rows. Codes/reservations remain distinct; carrier numbers may group repeated occurrences with source count.
- [ ] Mask verification codes in lists and the reader until explicit reveal/copy. Copy is one action; label codes older than ten minutes “likely expired” as a heuristic. Codes never enter desktop notifications or logs.
- [ ] Optional 60-second clipboard clearing is off by default and clears only if Waraka still owns the copied clipboard value. Respect the user’s hide-after preference.
- [ ] Tracking actions use a validated carrier HTTPS destination and explicit protected-link confirmation; never fetch tracking pages.
- [ ] Booking detail shows provider/type, source dates/times and zone uncertainty, place, confirmation and source email. Explicit Add to Calendar creates a linked local event, asks before ambiguous dates/zones, and prevents duplicates. Open provider page also requires confirmation.
- [ ] Tests cover common code formats, redaction/logging, expiry, clipboard replacement races, carrier grouping, booking zone display, calendar duplication and source navigation.

### Dependencies

- LIB-UI1 and LIB-1–5 parent #72; the relevant extracted-kind/query behavior and previous presentation story. 

## 4. LIB-UI4 — [Present and review receipts in the Library](https://github.com/ckimaita/waraka/issues/96)

Implement a receipt list with reliable currency-separated totals and a safe export workflow.

### Acceptance criteria

- [ ] List receipts by date and keep a linked attachment visibly primary when present; Go to email and open/save attachment use the established checked handoff.
- [ ] Filter by merchant, date range/year, amount range and currency. Show exact-decimal totals separately for each currency after all active filters; never mix currencies or include uncertain/unreviewed amounts.
- [ ] Show ambiguous amount/date/currency as uncertain. Let the user edit merchant, date, amount/currency, order number and attachment association; preserve reviewed corrections across extraction reruns.
- [ ] Export only the filtered rows as UTF-8 CSV with spreadsheet-safe formula handling and accurate decimal/currency values. File picker cancellation/failure is non-destructive.
- [ ] Empty/loading/partial/error/offline states, large result paging, keyboard/accessibility, localized numbers/dates, light/dark and account-switch tests are covered.

### Dependencies

- LIB-UI1 and LIB-1–5 parent #72; the relevant extracted-kind/query behavior and previous presentation story. 

## 5. LIB-UI5 — [Connect Library items to the message reader and shared review actions](https://github.com/ckimaita/waraka/issues/97)

Finish the message-first bridge and consistent item/source controls across Library tabs.

### Acceptance criteria

- [ ] At the top of an eligible message, show a compact extracted-item summary and a masked verification-code Copy chip. Link to the relevant Library tab while preserving the selected source message.
- [ ] A source action returns to the exact message/account and selected occurrence; stale navigation is ignored after account changes.
- [ ] Provide consistent review/edit/dismiss affordances where the item type permits; dismissals and corrections persist through retries/version upgrades and do not resurface silently.
- [ ] Show extraction coverage/limits honestly, including uncached bodies, protected/encrypted messages, malformed/limited content and pending jobs. Never imply absence means no item exists.
- [ ] No item action changes mail trust, downloads bodies, fetches URLs or writes codes to logs/notifications.
- [ ] Complete named keyboard commands, automation names, localization/light-dark states and headless UI regression coverage. Verify the Files and existing reader flows remain unchanged.

### Dependencies

- LIB-UI1 and LIB-1–5 parent #72; the relevant extracted-kind/query behavior and previous presentation story. Reader integration also depends on MAIL-4 safe-link handling and code privacy settings.
