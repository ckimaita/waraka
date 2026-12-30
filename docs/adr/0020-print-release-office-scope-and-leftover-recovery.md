# ADR 0020: Print release scope, Office handoff and leftover recovery

- Date: 2026-10-31
- Status: DECIDED by owner
- Requirements: MAIL-11, ATT-7, SEC-1, SEC-5
- Execution: #64 printing; S8 #11 and handoff #19

## Printing

Email printing is required for the first Windows release. This resolves the canonical phase ambiguity and matches the project Target release field. Preserve MAIL-11's explicit native dialog, readable headers/body, sanitization, blocked remote content, privacy and multipage/Unicode/cancellation acceptance. OS Print to PDF does not adopt an embedded PDF viewer. Printing remains not implemented; this decision is not release evidence.

## Initial Office Open scope

Initially support verified macro-free `.docx`, `.xlsx` and `.pptx` for checked external Open. Legacy `.doc`, `.xls`, `.ppt` and unverified/unsupported packages remain Save-only. File extensions alone do not establish eligibility. Bounded package inspection must demonstrate the package/type and detect macros or other disallowed active content before eligibility; malformed/encrypted/ambiguous/over-budget input must not become an ordinary-file success. No automatic extraction, macro execution or new library is authorized by this format decision.

Existing category, native rejection, origin verification, explicit confirmation and truthful scanner-unavailable rules remain in force. Inspection does not establish malware-free content. Current code still treats Office packages as unverified/Save-only until inspection and tests are delivered under #19.

## Startup recovery of temporary copies

Keep normal shutdown cleanup and additionally retry removal of Waraka's own tracked leftovers at startup after crashes or unsuccessful exit cleanup. Skip locked/inaccessible files and copies belonging to another running instance. Saved attachments are excluded; never sweep arbitrary temporary-directory contents or force another application to close.

The implementation must establish ownership/provenance and distinguish active sessions before deleting anything. Do not trust a directory name prefix, a recycled process ID or an arbitrary path in a manifest alone. Persist the minimum private cleanup metadata, protect it from path/redirection attacks, keep paths/names out of logs, bound background work and tolerate corruption/partial deletion. Technical storage/lease design and controlled crash/multiple-instance/locked-file fixtures remain implementation work, not decided APIs or a schema migration.

Startup recovery is not implemented by this decision. Normal exit cleanup already exists; Office inspection and startup recovery remain open on #19, with S8/native/platform acceptance still partial.
