# S8 Windows attachment handoff evidence — 2026-10-31

Status: **Windows checked handoff is implemented under ADR 0019; acceptance remains partial**. Initial prototype evidence and the subsequent production-flow validation are distinguished below. Owner policy is [ADR 0017](adr/0017-attachment-handoff-category-policy.md). This report does not close S8/#11 or implementation #19. No new library/dependency was added.

## Reproduce

```powershell
dotnet run --project spikes/App.AttachmentHandoffSpike -- --synthetic --report artifacts/s8-windows-handoff.json
dotnet test tests/App.IntegrationTests/App.IntegrationTests.csproj
```

Run on Windows with normal access to native cryptography facilities for the full integration suite. The native probe returns unsupported/exit 2 on other OSes; pure policy tests run cross-platform. The probe accepts only fixed synthetic fixture kinds, never mailbox content or arbitrary attachment paths. It creates disposable directories and never invokes an external file handler. The parent bounds each native worker to 20 seconds; a deliberately hung worker is killed after 500 ms to exercise cancellation/cleanup. This bound is a harness choice, not an adopted production timeout.

Measured host: Windows 11 x64, OS-reported version `10.0.22621`, .NET SDK 10.0.114. Windows version strings retain the `10.0` prefix. Report is generated under ignored `artifacts/`; the reproducible source and this result summary are tracked.

## Native API evidence

The COM ABI, IID, CLSID and method order were checked against installed Windows SDK `10.0.22621.0/um/ShObjIdl_core.h` and [Microsoft's SDK metadata source](https://github.com/microsoft/win32metadata/blob/main/generation/WinSDK/RecompiledIdlHeaders/um/ShObjIdl_core.h). Interop runs in an STA worker process, not on the application UI thread. It calls SetClientGuid, SetLocalPath, CheckPolicy and Save; Execute/Prompt are never called.

For email, Microsoft's [IAttachmentExecute guidance](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-iattachmentexecute) omits unverifiable Source/Referrer evidence. The prototype follows that guidance rather than inventing a sender-derived URL or leaking mailbox details into origin metadata. [CheckPolicy](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-iattachmentexecute-checkpolicy) distinguishes enable, prompt and disable; S_FALSE is prompt, not approval or malware detection. [Save](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-iattachmentexecute-save) can invoke trust services and modify/delete the file, so success alone is insufficient. The probe verifies origin evidence and rehashes content afterward.

## Observed results

| Case | Observed result | Policy result |
|---|---|---|
| Plain-text fixture | CheckPolicy S_FALSE, Save S_OK; Zone.Identifier present, bytes unchanged | Open requires confirmation; Save eligible |
| PDF-header fixture | Same native results as text | Open requires confirmation; Save eligible |
| PNG fixture | Same native results as text | Open requires confirmation; Save eligible |
| Inert `.cmd` fixture | Native policy rejected with HRESULT -2146697202; Save not called | Both Open and Save blocked |
| Origin ADS removed after native check | Missing protection detected | Open blocked |
| File changed after native check | Hash mismatch detected | Open blocked |
| File deleted after native check | Missing content detected | Open blocked |
| Deliberately hung synthetic worker | Parent terminated worker; generated directory removed | No handoff |

Eight harness scenarios completed as expected, zero real attachment launches, and all generated worker directories were removed. The PDF fixture tests handoff evidence with a synthetic header; it is not a valid-document renderer/security test. Native success is not a malware-free verdict. The synthetic command file contains only an inert comment and is never executed.

The regression suite adds 24 cases covering category/name/MIME/signature disagreements, native rejection/unavailability, explicit confirmation, archive/active-content Save warnings, and file mutation/deletion. An injected fake launcher receives no calls on blocked or unconfirmed paths and exactly one on the eligible confirmed path. That proves the prototype gate, not the current production view.

Full integration result: **139 passed, 1 skipped, 0 failed**. The skip is the existing Linux-only native-secret-store test on Windows. The prototype build and whitespace verification pass; existing solution analyzer-warning debt remains separately tracked. An initial restricted full-suite run failed Windows cryptography access; the normal-access rerun passed. No scanner, YARA rule, live malware download or actual external application was involved.

## Initial prototype findings and gates

1. Native rejection can be stricter than category Save eligibility. The observed command-file rejection must not be bypassed by directly writing the destination. Save-only category does not mean native policy must permit Save.
2. The Windows adapter needs a killable worker boundary. Merely wrapping COM in Task.Run does not cancel a hung native service. The probe demonstrates process timeout/cleanup, but is not a production worker protocol or OS sandbox.
3. Production Save needs staging, validation and publication that preserves origin evidence on the final destination. Test actual local/network/removable filesystems, unavailable ADS, existing-file overwrite/failure recovery and final filename changes. Removing an ADS in a disposable fixture is not equivalent to validating all those filesystems.
4. Production Open needs captured attachment/account identity, private temporary storage, post-confirmation content/evidence checks, cancellation and cleanup that does not delete files while an associated application needs them. At the initial prototype snapshot the view still used its previous generic warning/export/launcher path; ADR 0019 now replaces it.
5. The classifier is deliberately narrow. ZIP/compound Office containers stay unknown until bounded package inspection can establish ordinary versus macro/embedded-active content; extension-only recognition is insufficient. Signature matches are classification hints, not complete file-format validation or malware verdicts. The prototype must not be promoted as a universal detector.
6. Negative native policy/Save results conservatively block; COM/setup unavailability is separate. Production must test error/HRESULT distinctions and honor policy changes without conflating failure, unavailable scanning and no detection.
7. Native trust services may involve independently configured antivirus behavior. The probe issues no app-level network requests, but does not establish that Windows/registered security services cannot use their own cloud settings. Resolve/document that boundary before production adoption; never promise offline-only native services without evidence. YARA integration remains S19/#30/#71.
8. macOS quarantine/native launch behavior and Linux file-handler/origin/executable-permission behavior still require primary-source design and native evidence before their releases. Windows ADS or native success must not be presented as equivalent protection on those systems.

Proceed with the Windows production boundary and destination/Office fixtures under #19, using this evidence to settle technical details. S8 stays In progress; no feature, native release gate or cross-platform acceptance is marked complete by this spike.

## Repository quality gate

`scripts/check-quality.ps1` completed successfully with pinned Gitleaks 8.30.1: dependency restore/audit, Release solution build, solution whitespace verification, all tests (**239 passed, 1 existing platform skip**) and redacted history/worktree secret scans. No leaks found. The Release build retains 373 non-gating analyzer warnings in existing warning debt; it is not a warning-free build. No macOS/Linux native run or remote CI was performed for these unpushed changes.

## Subsequent production integration

The application handoff is now wired under [ADR 0019](adr/0019-windows-attachment-handoff-boundary.md); statements above that the view is unchanged describe the initial prototype snapshot. A new production-flow probe runs the actual Platform service and Desktop worker against synthetic files, with a fake external launcher. It confirms Save bytes/origin evidence, confirmed Open, native original-name rejection without overwriting an existing destination, and preserved S_FALSE prompt requirements. It launches no attachment handler.

```powershell
dotnet build src/App.Desktop/App.Desktop.csproj
dotnet run --project spikes/App.AttachmentHandoffSpike -- --production --desktop-executable C:/Projects/waraka/src/App.Desktop/bin/Debug/net10.0/App.Desktop.exe --report artifacts/handoff-production-flow.json
```

Use your own absolute built desktop executable path. `handoff-production-flow.json` records passed=true, Save=Saved with matching bytes/origin, Open=Opened through one fake launcher call, two confirmations, native rejection and preserved destination. Remaining gates are unchanged: no broad filesystem/native handler/Office/lifecycle or later-OS acceptance is implied.

Current integration quality gate: restore/audit, Release build, whitespace, **255 passed/1 existing platform skip**, history/worktree secret scans clean. New coverage comprises 14 service tests and 2 headless tests in addition to the 24 policy cases. The production worker also preserves prompt-required native results; negative native results cannot be overridden by Save renaming.
