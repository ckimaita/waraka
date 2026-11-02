# Ready issues review — 2026-10-31

Reviewed the live private Waraka Build project through GitHub CLI. Eight items were Ready at the review snapshot. Existing priorities, iteration assignments and target fields were preserved. Ready is scheduling intent, not evidence that prerequisites or release acceptance are complete. This report supplements the canonical register; it does not replace section 8 delivery order.

| Issue | Can proceed? | Practical scope and remaining constraints |
|---|---|---|
| [#4 S1](https://github.com/ckimaita/waraka/issues/4) | Partly | Controlled reader lifecycle/security checks can advance. Real-newsletter layout acceptance still needs the owner-approved corpus, explicitly kept pending; synthetic samples cannot replace it. Native acceptance on each later OS remains required. |
| [#7 S4](https://github.com/ckimaita/waraka/issues/7) | Yes, controlled slice | Extend MIME/draft/attachment/threading tests. Native RTL/IME/keyboard/accessibility evidence remains an acceptance gate; no rich-editor replacement is needed. |
| [#13 S10](https://github.com/ckimaita/waraka/issues/13) | Yes, spike | Prototype and prove actual Windows image-worker restrictions, resource limits and failure recovery before choosing an isolation backend. A separate process alone is not a sandbox. Keep later-OS evidence separate. |
| [#23 ACC-4](https://github.com/ckimaita/waraka/issues/23) | Yes | Implement controlled incremental-sync/capability/fallback fixtures after verifying the pinned MailKit API. Preserve pending edits and durable cursors; live credentials are not required to start. |
| [#25 Drafts/SMTP](https://github.com/ckimaita/waraka/issues/25) | Partly | Controlled provider/restart/uncertain-send tests can advance. #7 is an explicit prerequisite for full acceptance; Ready does not waive it. Live interoperability remains separately authorized. |
| [#28 labels](https://github.com/ckimaita/waraka/issues/28) | Yes | Inspect current provider capability/data boundaries, expose only supplied labels and test unsupported/account-isolated behavior. Do not invent provider APIs or label data. |
| [#44 NFR-4](https://github.com/ckimaita/waraka/issues/44) | **Started / In progress** | Independent controlled offline/replay acceptance with no registration/corpus dependency. Fixed the empty-body cache bug and added restart/reconnect coverage below. |
| [#65 printing](https://github.com/ckimaita/waraka/issues/65) | Yes, implementation can start | Feature scope is accepted; native print-dialog/security/Unicode/multipage acceptance must be demonstrated. Owner subsequently confirmed First Windows release in ADR 0020; the canonical requirement is reconciled. Printing does not adopt an embedded PDF backend. |

## Work advanced under #44

ReadMailService previously inferred cache completeness from non-null text/HTML. A successfully fetched empty or attachment-only message has a persisted body row but may legitimately have neither. Opening it retried the provider and failed offline even though its metadata was cached.

Use the persisted row as completion evidence for otherwise renderable content. Preserve the existing retry path for empty S/MIME CannotDecrypt/Unavailable states, so later certificate/platform availability is not accidentally frozen as an empty success. A truly missing row still fetches, propagates offline failure and remains uncached until a successful fetch. No schema, package, visible-string or network-policy change is needed.

Added eight regression cases:

- Four empty/attachment-only and ordinary/decrypted-content combinations survive disposal/reopening of the database service provider without any body fetch; attachment metadata and S/MIME state remain intact.
- A true cache miss fails offline, creates no false-success body row, reconnects successfully and subsequently opens from cache offline.
- Two unavailable-protection states retain their fetch retry path.
- Queued flags/moves and a local draft survive database service restart. Failed operations remain pending, reconnect applies them, completed operations are not replayed after another restart, and an interrupted send remains in review rather than being automatically resent.

Before the fix the four empty-cache cases failed and the other three initial cases passed. After the fix and the restart/replay addition, all 27 AuditRegressionTests passed. These are controlled provider/database tests; reopening dependencies against the same database is not an OS process-kill or real-provider acceptance test.

## Still open

Keep #44 open for the complete mirror-mode boundary/error/cancellation matrix, attachment cache-miss/restart/account-removal acceptance, native process-exit/restart evidence, real-provider validation when authorized and Calendar/Contacts offline behavior when those workspaces are delivered. Existing focused tests elsewhere provide additional evidence but do not establish blanket acceptance. S8/#20 work and its pending gates remain intact; no unrelated issue was closed or reprioritized by this review.

Full repository quality gate passed after this change: dependency restore/audit, Release build, formatting, **263 tests passed/1 existing Linux-only platform skip**, and redacted history/worktree secret scans clean. Non-gating analyzer debt remains. No live mailbox, newsletter corpus or actual SMTP delivery was used.
