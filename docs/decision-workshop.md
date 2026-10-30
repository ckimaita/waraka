# Remaining decisions workshop

Prepared 2026-10-30 after commit `9937c5e`. This worksheet separates accepted owner choices from remaining proposals. Recommendations below are not approvals and do not close validation spikes. Existing DECIDED requirements remain authoritative.

## Spike decisions versus evidence

| Item | Existing direction/evidence | Recommended next position | Owner input still useful | Engineering evidence still required |
|---|---|---|---|---|
| S1 HTML rendering | Native Avalonia WebView candidate selected; sanitizer/CSP/text fallback implemented. No completed native three-platform newsletter run. | Retain the native candidate. Missing runtime keeps cached plain text usable and explains how to restore HTML. Supported release targets must pass HTML/security tests. Revisit CEF only for a demonstrated blocker. | Minimum OS versions and CPU architectures that first users need. | Native security/navigation/remote-content checks, 20-newsletter corpus, runtime installation and missing-runtime behavior on the actual target matrix. |
| S2 DAV | WebDAVClient is an approved transport candidate; DAV provider remains unimplemented. Owner already chose controlled local tests. | Test Radicale and Nextcloud as two independent local/CI DAV implementations, with calendar/contact discovery, CRUD, ETags/preconditions and incremental/deletion cases. Keep protocol logic in App.Dav and preserve raw records. | Hosted-provider priority after local validation: iCloud, Fastmail, Nextcloud hosting or others. No live credentials needed for this first stage. | Execute both servers, document transport gaps and then accept/reject the candidate through the spike ADR. Generic WebDAV support alone is insufficient. |
| S3 credentials | Native adapters selected; Windows round trips pass. No file-secret fallback. | Keep the OS-store policy. Missing Linux Secret Service leaves cached reading available and authenticated operations unavailable with an actionable explanation. Separate this from certificate/key support. | For S/MIME, should v1 cover imported personal software certificates only, or also smartcards/hardware tokens? Recommend software certificates first, with hardware support considered separately. | macOS/Linux native execution and key-store capacity/failure checks. Prove MimeKit signing/decryption with the chosen native private-key integration; public certificate metadata and credential blobs are different storage concerns. |
| S5 localization | .resx/SmartFormat selected; plural/runtime/pseudo/RTL/CJK pipeline tests pass. Partial translations are fixtures. | Start with Git-reviewed .resx contributions, documented placeholders/plurals and human language review. A hosted translation service can be evaluated later if needed. | Name the 2–3 launch languages beyond English and who can review them. Arabic/Japanese/Russian fixtures do not select launch languages. | Translator guide, complete strings, placeholder consistency, reviewed translations and screen-reader/RTL/text-expansion checks. |
| S6 performance | Production-schema 100k search P95 23.35 ms; storage evidence only. Existing default budgets remain in force. | Keep under-2-second usable startup, under-200-ms search, under-500-MB resident memory and smooth scrolling targets; test realistic stores while syncing. Do not relax budgets before profiling. | Agree on a representative reference machine and expected mailbox/attachment profile. | Cold-start, virtualized scrolling, whole-app memory, concurrent sync and attachment-heavy measurements on the target systems. |
| S7 PDF | PdfLibCore is an unevaluated-at-runtime rendering candidate; PDF preview backend is OPEN. PNG/JPEG previews exist. | First evaluate bounded raster page rendering with page/zoom keyboard controls; do not adopt old native binaries by default. | Is embedded PDF preview a launch priority, or can safe external open cover an initial release while the spike proceeds? | Maintained native PDFium/ABI/RIDs, hostile/encrypted/large PDFs, resource/crash/timeout isolation, notices and accessible viewer behavior. |

## Other blockers and choices

- **CI execution:** the commit is local. Running the authored GitHub workflow against it requires publishing the commit and accessing the repository's Actions results. No push or workflow run has been performed as part of the commit request.
- **Provider registrations:** controlled OAuth tests do not provide a Google Desktop OAuth registration or production verification. Graph implementation will also need the owner's Microsoft application registration. Client secrets/tokens should be entered through secure configuration, not chat.
- **Development tooling:** local container tooling is not available on this workstation. The first controlled DAV runs can use Linux CI containers, consistent with T-06. Installing local tooling is a separate operational choice.
- **Preview/window acceptance:** confirm the minimum useful window and final preview MIME set after inspecting the responsive layouts. Current breakpoints and 640×480 shell minimum are implementation values, not accepted product minima.
- **Calendar UI:** the reviewed calendar widget is excluded. Existing iCal.NET/NodaTime domain choices stand; no replacement widget has been selected.
- **Remaining implementation:** mail sorting/advanced filtering, older-message reply metadata, compose attachments/autocomplete/signatures, full accessibility/state coverage and Calendar/DAV/Contacts/Graph are work items. They cannot be closed by an owner decision alone.
- **Deliberately deferred:** dark theme, Google Calendar/People APIs, mobile, packaging/signing/auto-update and the other explicitly deferred features stay out of the current development scope. This workshop does not reopen them.

## Suggested discussion order

1. Confirm first-user platform needs, launch languages and S/MIME hardware scope.
2. Set hosted DAV priorities, PDF-preview priority and minimum-window expectations.
3. Turn accepted choices into the relevant ADR/spec updates; record engineering tasks and acceptance criteria separately.
4. Authorize publishing/running CI when ready, then gather S1/S2/S3/S6 evidence. Retain the prior controlled-test-only choice until the owner changes it.

Sources of truth: [tech decisions](03-tech-decisions.md), [spike/roadmap definitions](06-roadmap-and-open-questions.md), [progress tracker](implementation-and-progress-tracker.md), [library evaluation](library-evaluation-2026-10-30.md). Platform matrices must be checked against [Avalonia's current support policy](https://docs.avaloniaui.net/docs/supported-platforms) and each native dependency before a release matrix is finalized. The transport scope is documented by [WebDAVClient upstream](https://github.com/saguiitay/WebDAVClient).

## Accepted owner choices (2026-10-30)

- Launch languages: English (en-US), Spanish, French and Swahili. Regional variants and reviewers remain open; existing partial resources are not completed launch translations.
- S/MIME: imported personal .p12/.pfx software certificates first; smartcards/hardware tokens deferred beyond v1. Native key storage and signing/decryption still need S3 evidence.
- Platforms: Windows x64 first; macOS and Linux later. Minimum Windows version remains open. S1/S3/S6 require Windows evidence for the first release and native evidence on each later target before shipping.

Accepted scope is recorded in [ADR 0012](adr/0012-launch-languages-and-smime-scope.md).

## Additional accepted choices (2026-10-30)

- Windows 11 x64 is the first release target; the development PC is the initial performance reference, with specifications recorded alongside results.
- Controlled Radicale and Nextcloud servers come first for S2; hosted-provider priorities remain open.
- Embedded PDF preview is post-launch work. Explicit safe external opening covers PDFs for the first Windows release; S7 and backend selection remain open for later adoption.

These accepted choices supersede the corresponding owner-input questions in the proposal table above. Minimum useful window size, regional language variants/reviewers and operational CI/OAuth setup remain outstanding.

## Final language/window choices (2026-10-30)

- Neutral es/fr/sw resources with Git review; human language review remains required before launch. Regional variants are not required for the initial release.
- Supported main-window minimum: 1024×768 logical pixels. Smaller layouts are best effort; implementation and validation at the accepted minimum remain work items.

These choices supersede earlier open questions about regional variants, contribution workflow and minimum window size. Remaining gates are primarily engineering evidence, translation reviewer assignment, CI publishing/access and provider registrations.

- Initial attachment previews: PNG/JPEG only, confirmed by the owner. PDF and other formats use explicit Save/Open; extra codecs require resource-limit tests before later adoption.
