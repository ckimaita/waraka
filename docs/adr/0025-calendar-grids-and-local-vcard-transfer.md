# ADR 0025: Calendar grids and bounded local vCard transfer

Date: 2026-11-01. Status: DEFAULT implementation choices for ADR 0023 local Calendar/Contacts scope. No new dependency or provider is adopted.

## Calendar presentation

Use the existing event resources/recurrence codec with day cells: one day, seven culture-aligned week days, or a six-week/42-cell month grid. Include adjacent-month days with reduced emphasis, mark today, and provide previous/next/today and direct-date navigation as named commands. Month heading names the selected month; date labels and row captions follow UI culture. Timed rows show viewer zone and, when different, event-local time/zone. Multiday membership uses half-open intervals: an event ending exactly at midnight does not occupy that next day. All-day end dates remain exclusive. A skipped civil day has no timed membership. Existing per-query input/result limits remain.

A clicked appointment selects the underlying occurrence; edit/delete actions still target the entire series and require explicit deletion confirmation. Changing selection cancels pending deletion. Do not present this first grid as an hour-positioned timetable, drag/drop editor or completed exception UI. No schema changes are required.

## Local vCard boundary and evidence

Implement an application-owned UTF-8 text-field subset of vCard 3.0/4.0 through Core `IContactDocumentCodec`, with parsing in App.Mail and transactional storage in App.Data. Use existing MimeKit address parsing. Reference formats: [RFC 6350](https://www.rfc-editor.org/rfc/rfc6350.html) and [RFC 2426](https://www.rfc-editor.org/rfc/rfc2426.html). The implementation is original project code, not copied RFC code, and adds no package/license obligations.

Import/export is explicit through native file pickers; source media URIs are never fetched. Limit a transfer to 2 MiB UTF-8, 1,000 cards, 30,000 physical lines, 1,024 properties and 65,536 characters per card, plus existing contact field limits. Reject unsupported versions/encoding parameters, malformed/nested resources, injected controls and ambiguous multiple formatted names. This is not a universal vCard compatibility claim. Current unsupported subsets include v2.1, encoded/alternate-character-set properties and multiple FN language variants; show an actionable error instead of partial silent import.

Core contact DTOs now expose existing uid/vcard_text metadata; no new migration is needed. Parse/validate the full import before the single write transaction. Deduplicate by personal UID within that transaction, skipping existing IDs without overwriting user edits. UID-less cards use a deterministic normalized-source hash; this is repeat-import identity, not contact merge/deduplication. Historical/account-owned contacts are not adopted or overwritten. Failed validation commits no contacts.

Export matching local contacts, bounded to 1,000 with overflow/error feedback, not just the first displayed 200. Preserve source version, unknown properties, and unchanged address/phone labels. Regenerate supported edited fields and fold UTF-8 lines without splitting Unicode scalars. Unsupported richer semantics remain stored inertly rather than exposed as editable fields. Source raw metadata stays in the existing unencrypted local database under STORE-2; no credentials/media retrieval/logging is added.

Fixtures cover both versions, Unicode/folding/escaping, stable identity, unknown fields/labels, malformed/oversized input, repeat imports preserving edits and production-host import/export. These satisfy the bounded local vCard decision slice; production DAV/Graph and their broader S16 mapping remain post-v1. Windows native file-picker interaction remains focused acceptance work, separate from parser/store/headless evidence.
