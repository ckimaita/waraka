# UI redesign execution — 2026-10-30

Historical/revision-specific evidence. Current requirements, backlog, status and ordering are maintained only in [the product register](01-product-spec.md#7-current-implementation-and-acceptance-register); later entries supersede earlier observations in this record.

Owner-approved scope: use `mocks/New-UI.html` throughout the implemented desktop UI, preserve features missing from it, and provide light/dark appearance. Attachment handoff, database tuning and the remaining security recommendations go to the backlog.

## Implemented

| Surface | Change / retained behavior |
|---|---|
| Shell | Top navigation with labeled icons and active destination; unavailable Calendar/Contacts remain disabled; native OS chrome; sync/status footer retained |
| Appearance | Shared light/dark semantic colors and Fluent palettes, System/Light/Dark menu and settings picker, persisted preference; existing windows/views remain alive on changes |
| Mail | Contrasting folder/index/reader surfaces, indigo selection/actions, compact spaced rows, clearer reader hierarchy; both adjustable dividers and all filters/actions retained |
| Reader | Primary reply actions visible, secondary actions/move under More actions; wrapping privacy notice, remote-content controls, S/MIME status and HTML/plain switching preserved |
| Attachments | Filter/results/details cards, document icons, list/grid/sender grouping, previews and all handoff/navigation actions retained |
| Compose | Shared card/surface treatment; plain-text editor, attachments, autosave, signature, S/MIME, undo and draft controls retained; fixed action footer stays visible while the editor/options scroll |
| Settings/account setup | Appearance/language first, separate account/storage/recovery cards; discovery/review/manual configuration and mirror policies retained |
| Supporting dialogs | Shared theme/control styles apply to command palette, draft picker and confirmation windows; palette spacing and primary action refined |

Corrected an existing integer-negation visibility binding which displayed the empty-message notice with populated results. Navigation items now belong to each shell instance, preventing shared selection state across windows/tests. No new package or schema migration is required; only `ui.theme` is added to the existing settings keyspace. Source and neutral es/fr/sw resources contain 269 keys; those translations still require human review.

## Evidence

- Audited restore, Release solution build, whitespace verification and redacted Gitleaks history/worktree scans pass.
- Full suite: 186 passed, one Linux-specific test skipped on Windows. Includes preference reopening/invalid-value rejection, live theme resource updates, retained active view, minimum-width top navigation, existing splitter tests and localization parity.
- Final privacy-banner and compose-footer adjustments: desktop build and all 51 headless UI tests pass. A dedicated 800×600 compose test keeps footer actions outside the scroll host.
- Native Windows synthetic-data review exercised light/dark Mail, Attachments and Settings; ongoing visual acceptance is distinct from automated checks. No live mailbox or credentials were used for the preview.

Logs are ignored local artifacts: `artifacts/redesign-quality.log` and `artifacts/redesign-compose-tests.log`.

## Acceptance limits and follow-ups

Human visual feedback, translated layouts, full screen-reader/high-contrast/text-scaling checks and macOS/Linux native appearance acceptance remain release work. Authored HTML retains its own colors; theme changes do not invert email documents. This is the presentation of implemented workflows, not implementation of Calendar/Contacts/Graph or new attachment protection. The owner's HTML mock remains an input document and is not loaded by the production application.

See [ADR 0016](adr/0016-mock-guided-desktop-redesign-and-appearance.md), [backlog](backlog.md) and [progress tracker](implementation-and-progress-tracker.md).
