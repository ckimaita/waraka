# ADR 0019: Windows attachment handoff boundary

- Date: 2026-10-31
- Status: DEFAULT technical implementation for Windows; remaining S8/#20 acceptance OPEN
- Policy: owner-decided [ADR 0017](0017-attachment-handoff-category-policy.md)
- Evidence: [S8 prototype](../s8-windows-handoff-spike-2026-10-31.md), production probe `ProductionHandoffProbe`
- Requirements: ATT-7, SEC-1, SEC-5

Use a shared Core category policy, Platform staging/native checks, a dedicated Desktop worker entry point and UI confirmation/launcher callbacks. No new package or dependency license is introduced. The UI never writes attachment bytes directly to a picker stream or bypasses the shared service to launch them.

## Windows boundary

Use the documented IAttachmentExecute ABI, verified against the Windows SDK, in an STA child process. Invoke CheckPolicy and Save; never invoke Execute or Prompt. Preserve CheckPolicy S_FALSE as a required confirmation, including Save, rather than treating it as approval. Negative policy/Save results conservatively block handoff; unavailable setup/timeout cannot authorize Open. Microsoft documents that Save may alter/delete content and attach origin evidence, so rehash and verify evidence after it. Sources: [CheckPolicy](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-iattachmentexecute-checkpolicy), [Save](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-iattachmentexecute-save), [email guidance](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-iattachmentexecute).

The worker receives only a staged local path through redirected stdin, not command-line attachment names or mailbox metadata. It initializes no application host, account sync, credentials or logging; returns only a numeric protection state; and is terminated/awaited on cancellation or a 20-second timeout. It is a killable native-call boundary, not an OS sandbox or a malware scanner.

Do not set a fabricated sender-derived Source/Referrer. The native default Restricted zone follows Microsoft's email guidance. The application implements no content upload/cloud reputation request, but independently configured Windows/antivirus services may have their own network policy. This integration neither changes those settings nor promises that those services are offline. YARA and its truthful verdict lifecycle remain separate work.

## Staging and publication

Use randomly named private directories. On Windows, create the directory with a protected DACL granting the current user inherited full control; on Unix use mode 0700 and never add file executable permissions. Reject unsafe requested destination leaf names. Keep original and target filename/type assessments separate; a Save rename cannot turn a blocked native original into an unchecked transfer.

For Save, stage beneath the selected destination's parent, check the original filename and requested filename, verify bytes/evidence after checks and confirmation, then rename on the same filesystem. Do not truncate an existing destination before validation. Native rejection cannot fall back to raw stream copying. The normal NTFS fixture proves origin evidence survives publication. Unsupported/private-staging failures fail closed; actual network/removable/metadata-losing filesystem acceptance remains OPEN.

For Open, allow only recognized ordinary content with verified origin protection and explicit confirmation every time. Recheck content, origin and account/cancellation state after confirmation. Hold a read lease during launcher handoff so checked bytes cannot be concurrently written. A successful handoff means the associated launcher accepted the request, not that the external application is safe or finished.

Failed/cancelled transfers remove their owned staging directories after the worker exits, with checked cleanup paths and no permission weakening. Successfully opened copies remain private during the session. The owner chose cleanup when Waraka closes: cancel/drain handoffs, then attempt removal off the UI thread. Locked/inaccessible copies are not forced closed or deleted. The confirmation tells the user to finish external use first. Crashes/forced exit, leftover recovery and account-removal lifecycle remain #20 acceptance work.

## UI and conservative limits

Keep named `att.open`/`att.save` commands. Capture the attachment before the picker/dialog so selection changes cannot retarget it; cancel on view detach and reject publication after account changes. Warnings/statuses are localized, the dialog scrolls long content, action buttons remain visible, Cancel is the default/Escape action, and eligible Open states explicitly say malware scanning is unavailable.

Current eligible signatures: PDF, PNG, JPEG and bounded UTF-8 plain text with matching names/MIME. Unverified Office containers, legacy compound documents, oversized text, unknown formats, disguises, active content and archives remain Save-only. Signature recognition is not full format validation or a malware-free verdict. Establish bounded package inspection before calling a document macro-free; do not silently classify `.docx` as ordinary solely by extension.

On macOS/Linux the production native adapter explicitly reports unavailable: Open is blocked, and Save requires an origin-protection warning. This is an interim conservative fallback, not native acceptance or equivalence to Windows. Their native adapters/fixtures remain S8 release gates.

S8/#11 and production issue #20 stay open. This ADR selects the tested Windows boundary while preserving pending package inspection, crash/leftover-copy recovery, native visual/handler checks, error distinctions, broader destination filesystems and later-OS evidence.

Owner decision (2026-10-31): remove opened temporary attachment copies when Waraka closes. Shutdown cancels/drains active handoffs, then attempts deletion only of this session’s tracked private staging directories, off the UI thread. Locked/inaccessible files are left intact without forcing external applications closed or weakening permissions. Saved files are not deleted. The Open warning explains that external use should finish before Waraka closes. Crashes/forced termination and leftover-copy recovery remain #20 acceptance limits. This supersedes the earlier indefinite-retention/cleanup-choice notes.

[ADR 0020](0020-print-release-office-scope-and-leftover-recovery.md) settles follow-up scope: verified macro-free modern Office formats first, legacy/unverified Save-only, and startup recovery of tracked owned leftovers with locked-file/active-instance exclusions. Package inspection and startup recovery are not yet implemented.
