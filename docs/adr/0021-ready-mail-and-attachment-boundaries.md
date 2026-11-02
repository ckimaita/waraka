# ADR 0021: Ready mail and attachment implementation boundaries

Date: 2026-11-01. Status: DEFAULT implementation choices; owner scope remains DECIDED in ADRs 0017 and 0020.

## Choices

- Inspect modern Office packages in a bounded, killable child process. Accept only a conservative macro-free OOXML subset: matching MIME/extension and package roots, bounded ZIP directory/inflation/XML, no encryption, macros, embedded binaries, active fields or external relationships. Unrecognized packages remain Save-only. This is structural inspection, never a clean malware verdict; YARA is not integrated.
- Track temporary Open copies beneath an application-private GUID session root. An exclusively obtainable ownership-marker lease identifies abandoned sessions. Startup and exit cleanup touch only owned flat transfer directories, skip active/locked/reparse/unexpected entries, and never sweep saved attachments. Cleanup failure must not prevent cached mail startup; checked Open remains fail-closed.
- Print a captured message/header snapshot in a separate native preview with a white print stylesheet. Encode headers, re-sanitize HTML, deny remote requests and scripts, and keep PDF probe output in memory. Request native print UI without claiming delivery to a printer. Native keyboard focus, cancellation and printer failure remain acceptance gates.
- Store provider labels as bounded nullable JSON in migration 5: NULL means unavailable/unknown; [] means supported and empty. Fetch Gmail labels only when GMailExt1 is advertised. Folder hierarchy and counts retain their existing meanings.
- Persist IMAP UIDVALIDITY/UIDNEXT/HIGHESTMODSEQ and a mirror-policy fingerprint in the existing mail sync_state fields. Use QRESYNC when enabled or CONDSTORE otherwise; reject incomplete, changed-policy, reset, rollback and NOMODSEQ baselines. Full header reconciliation remains the fallback. Delta mode still searches all nondeleted UIDs to reconcile removals. Advance checkpoints only after successful processing.
- Surface account-scoped classified sync problems from job_failures, never raw exception messages. Track overlapping running jobs separately; refresh outstanding errors after completion and guard stale asynchronous results.

## Evidence and consequences

Controlled TLS, database-reopen, headless and native probes are recorded in [execution evidence](../ready-work-execution-2026-11-01.md). No dependency was added. Live provider interoperability, native accessibility/IME, printer acceptance, destination-filesystem and later-OS handoff acceptance remain separate gates. Conservative Office rejection is intentional; unsupported files retain explicit Save under policy.
