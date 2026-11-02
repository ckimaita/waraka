# S20 result: bounded item-first Library design

Date: 2026-11-02. Synthetic fixtures only, as authorized by the owner. Reproduce with `dotnet run --project spikes/App.LibraryExtractionSpike -c Release`; the reusable harness also runs in integration tests. No user mailbox samples were read.

## Controlled evidence

The 39-case corpus checks actual selected fields, not just item counts: HTML/plain links and deduplication/misleading text; four launch-language code contexts and case preservation; three carriers; five booking categories, missing/conflicting zones and different departure/arrival offsets; USD/EUR/KES, two document number formats, ambiguous amounts/currencies, microdata, filenames and inert hostile content. All expected supported items/fields match in the captured run: Links 6, Codes 6, Tracking 3, Bookings 11, Receipts 9 true positives, with zero false positives/negatives. Reruns are deterministic. These 100% synthetic precision/recall figures do not estimate real-mail performance or satisfy the owner's 98%/90% representative-mail release targets.

Input/item limits and early cancellation are exercised. A controlled loopback listener receives no connection while remote images/scripts/frames are parsed/sanitized. SQLite experiments preserve corrections/dismissals on version rerun, clear base payload on body eviction, cascade account deletion and retain a decimal value above IEEE double's exact-integer range as text. These experiments select the storage approach; production migration, job, source-ownership, group reconciliation and UI acceptance still need implementation/tests.

The first run found a false extra destination: visible misleading anchor text was also treated as a bare URL. HTML-derived bare-link discovery now excludes anchor text while retaining the anchor's actual destination. Strict schema machine-price parsing rejects comma/grouped values; human text uses document culture when known and otherwise stays uncertain. Arrival offsets convert into the explicit departure zone; precise offset-only bookings normalize to UTC with original source strings/offsets retained. Unknown dates stay unknown rather than inventing transaction dates.

## Selected implementation budgets

Per message: at most 1048576 UTF-16 characters each of text/HTML, 10000 raw HTML tag starts, 32 structured blocks / 262144 aggregate characters, JSON depth 32 / traversal depth 24 / 1000 visited object-array nodes, and 256 resulting items. URLs are at most 2048 characters. Regex uses .NET non-backtracking with a 250 ms timeout; a three-second elapsed check between extraction phases is not a hard process timeout. Oversized/unsupported work gets coverage feedback, with no silent body fetch. No PDF/image text or OCR is included. Schema contexts are interpreted inertly; no remote context resolution or JavaScript engine is used.

Carrier patterns/HTTPS URL templates are authored versioned JSON embedded in the application, not downloaded rules. The combined code/rules version drives reruns. Known schema data takes precedence over templates and generic heuristics; that rank is not sender authentication. Receipt price guidelines were checked against [schema.org price](https://schema.org/price), [totalPrice](https://schema.org/totalPrice), [Invoice](https://schema.org/Invoice), [Order](https://schema.org/Order) and reservation type definitions. No dependency or feed is newly adopted; existing pinned NodaTime, HtmlSanitizer/AngleSharp and the bounded iCal.NET adapter provide the boundaries.

## Owner decisions

Skip encrypted S/MIME messages, including locally decrypted copies; unknown protected classification fails closed. Mask codes until explicit reveal/copy, label ten-minute-old codes likely expired as a heuristic, and keep optional clipboard clearing off. Build with synthetic fixtures now, require representative review before release, and require review of uncertain bookings/amounts before Calendar creation/totals. On body eviction remove extracted base payload and hide items, retaining user correction/dismissal metadata until source/account deletion. See ADR 0032 for source identity, reconciliation, privacy and delivery decisions.
