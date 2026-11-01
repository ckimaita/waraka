# ADR 0017: Attachment handoff category policy

- Date: 2026-10-31
- Status: DECIDED by owner for category and handoff behavior; native implementation/validation pending
- Requirements: SEC-1, SEC-5, ATT-7
- Execution: [S8 #11](https://github.com/ckimaita/waraka/issues/11), [handoff implementation #20](https://github.com/ckimaita/waraka/issues/20)

The owner accepted the proposed attachment category policy during the S8 workshop. This is a target policy, not evidence of implementation or completed native validation.

| Category | Open from Waraka | Explicit Save |
|---|---|---|
| Recognized ordinary documents, including PDF and macro-free Office files | Eligible after checks and confirmation | Allow |
| Images | Existing PNG/JPEG preview remains; external Open eligible after checks | Allow |
| Executables, installers, scripts, shortcuts and launchers | Block; offer Save | Allow with explicit warning |
| Macro-enabled documents, HTML/SVG and other recognized active-content formats | Block; offer Save | Allow with explicit warning |
| Archives, including password-protected archives | Block; no automatic extraction | Allow with warning |
| Unknown formats or filename/content mismatches | Block; explain uncertainty | Allow with warning |
| Files explicitly blocked by native security policy | Block | Honor the native rejection; no bypass |

Classify using filename, declared type and detected content together; an extension alone does not establish an ordinary or macro-free document. An eligible file is not a safe-file verdict. External Open hands content to the associated application, whose processing is outside Waraka's reader protections. PDF handoff does not adopt embedded PDF preview or close S7.

There is no in-app Open-anyway bypass for blocked categories. Sender trust does not bypass category restrictions. Deliberate Save remains distinct from launching, subject to native security rejection. Never automatically execute, elevate permissions or extract archives.

The target is shared across Windows, macOS and Linux, with Windows 11 x64 delivery first. S8 must validate native adapters and prove blocked cases never invoke a launcher on each release platform. Category agreement does not select native APIs or establish equivalent OS protection.

## Decided handoff behavior

The owner accepted these remaining policy choices on 2026-10-31:

- Ask for confirmation on every eligible external Open initially; no remembered consent or sender-based bypass.
- If required origin metadata/protection cannot be applied or preserved, block external Open. Permit explicit Save after a warning explaining the missing protection, unless native security policy rejects the file.
- Scanner unavailable does not alone block an otherwise eligible file. Require Open confirmation and clearly show “Malware scanning unavailable.” This is not a no-detection or clean verdict. Category restrictions, origin requirements and native rejection still apply; S9 must separately settle other scanner outcomes such as errors/timeouts.
- Explicit native security rejection always blocks handoff, including Save; no user override in Waraka. Distinguish a rejection from unavailable protection.

## Remaining evidence

Native origin/trust API behavior, failure/cancellation, file mutation races, temporary-copy permissions/lifecycle and cleanup require controlled prototypes and tests. No native backend is adopted by this ADR. S9 retains scanner-backend and remaining verdict-lifecycle decisions.

S8 policy workshop choices above are settled; S8 remains open for native prototypes, technical decisions and validation evidence. Implemented ATT-7 behavior remains the current baseline until the handoff change is delivered.
