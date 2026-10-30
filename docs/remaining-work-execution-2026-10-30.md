# Ordered remaining work: execution evidence

The seven-item list remains active, adjusted by ADR 0012: Windows 11 x64 first, macOS/Linux later, embedded PDF preview post-launch. This is an execution record, not completion of all seven items.

| Item | Evidence added | Remaining gate |
|---|---|---|
| 1 CI/native spikes | Commit b6c6535 passed Windows, macOS, Ubuntu and secret-scanning jobs in [run 41090854326](https://github.com/ckimaita/waraka/actions/runs/41090854326). Windows probe startup/manifest/fallback/navigation-replay defects corrected; a synthetic native HTML navigation succeeds. Windows imported-key signing/decryption spike passes. | New changes need CI; native HTML/newsletter/security corpus remains open. Baseline CI native secrets passing is not macOS/Linux S/MIME or WebView certification. |
| 2 OAuth | Owner reconfirmed no Google registration; continue existing controlled tests. | Google registration/verification and provider acceptance; other consumer OAuth/Graph implementations. No client ID was fabricated. |
| 3 Mail interoperability | Actual TLS Drafts APPEND/retry fixture passes, with one APPEND for a repeated revision and no EXPUNGE. | Independent production-server Drafts behavior, IDLE/QRESYNC optimization and provider corner cases. Controlled tests remain the owner-approved boundary. |
| 4 Mail UX | SQL sort/filter-before-paging, UTC date validation, named filter command, minimum window enforcement and regression coverage. | Full focus/screen-reader/state coverage and reviewed es/fr/sw translations. |
| 5 Compose | Durable attachments, explicit per-account signatures, account-owned local recipient suggestions and Windows S3 key-use evidence. | Production certificate management, S/MIME compose/read/trust integration and broader recipient indexing/UX. |
| 6 Attachments/DAV/Calendar | PNG/JPEG preview scope accepted. Local Windows Radicale 3.9.0 and pinned Nextcloud CI pass both DAV profiles. | Linux Radicale transport failure, full discovery/provider persistence, Calendar/Invites/Contacts/Graph implementation and native/large-data attachment acceptance. PDF remains deferred. |
| 7 Performance | Native startup/memory reporting against an explicit synthetic production-schema fixture, with stage timings and reference hardware. | Startup target currently missed; smooth scrolling, concurrent sync, cached attachment bytes and representative workloads remain unmeasured. |

## Reference environment and results

Windows 11 Enterprise Evaluation, build 22621, x64; AMD Ryzen 7 6800H; 14.6 GiB available physical RAM; approximately 125 GiB Microsoft virtual disk (physical storage type unavailable). This is the owner's agreed initial reference, not a newly selected minimum-spec machine or minimum Windows servicing baseline.

The store has 100,000 cached synthetic messages and 25,000 remote PDF metadata occurrences, with no credentials or live server configuration. It is not a realistic distribution of cached attachment bytes. The fixture generator refuses a nonempty destination and writes `waraka.db`, matching AppPaths. An initial empty-store launch used the wrong database filename and was discarded.

- First populated native observation: 5,292.80 ms from Main to usable cached mail; working set 182,001,664 bytes.
- Three repeated fresh-process profiles (OS caches not flushed): 3,455.99 / 3,700.12 / 3,654.99 ms; working sets 169,779,200 / 169,218,048 / 168,779,776 bytes.
- Median profile stages: host created 339.69 ms, framework initialized 1,091.30 ms, storage ready 1,482.49 ms, host started 1,808.62 ms, window constructed 2,480.38 ms, window shown 3,024.71 ms, cached mail usable 3,654.99 ms.
- Repeated fixture-generation storage benchmark: planning-query P95 54.82 ms; folder page 3.07 ms. Attachment metadata is added after those query timings; do not interpret this as a filename-search or whole-app measurement.

The under-500-MB memory target passes this scenario. The under-2-second startup target fails; retain the target and profile initialization/UI construction. These observations occurred during development with other tools running; they are diagnostic evidence, not a controlled release certification. No frame-time or live-sync result is claimed.

## Account troubleshooting follow-up

A user-reported missing Inbox was traced to servers whose personal namespace is `INBOX.`: listing its children omits the Inbox root. Folder discovery now explicitly includes `ImapClient.Inbox`, deduplicates it and enumerates all personal namespaces. Folders are persisted and announced before body downloads, and Inbox sorts first. A real TLS fixture covers the omitted-root case.

The reported four-message Sent list matched the selected 90-day mirror window. The owner chose all Sent headers with bodies on demand; that folder override was applied without changing the account's general window. The running app then indexed 596 Sent headers. After a normal rebuild/restart and refresh, the corrected provider discovered Inbox and initially cached 95 messages. Only local policies and aggregate counts were inspected; no message contents or credentials were extracted. This is limited real-account remediation evidence, not a comprehensive provider certification or authorization for unrelated live-mail testing.

Policy changes now clear affected resume cursors and request a due account sync. The message-list paging button is in the message pane. A 501-old-message fixture proves that a folder-level headers override crosses pages without fetching bodies.

The renderer diagnostic identified the platform's own `data:text/html` navigation as the cause of the failed HTML load. Only a pending host-created HTML data document (or about:blank) can bypass external-navigation confirmation; arbitrary data media types, completed loads and external URLs do not. Pure policy tests cover this boundary. A later native probe confirmed that the guard allowed the host document, but duplicate adapter-start navigation cancelled it. Removing the redundant load (the control already replays its cached document) and treating cancelled loads separately from persistent failure produced a successful synthetic native navigation. Real-newsletter/security corpus acceptance remains open.

## Reproduce

```powershell
dotnet run --project spikes/App.PerformanceSpike -c Release -- --fixture-directory artifacts/performance-store-new --output artifacts/storage-profile.json
dotnet build src/App.Desktop -c Release
./src/App.Desktop/bin/Release/net10.0/App.Desktop.exe --data-directory C:/Projects/waraka/artifacts/performance-store-new --performance-report C:/Projects/waraka/artifacts/desktop-profile.json
./scripts/run-dav-radicale.ps1 -Python /absolute/path/to/python-with-Radicale-3.9.0
```

Set telemetry opt-outs as described in the quality policy. Radicale runs only on loopback with generated disposable credentials, uses fixture-prefixed collections, and is stopped by the script. The standalone harness rejects hosted endpoints. Its temporary plain htpasswd file is test-server material, not a user account credential; it is deleted by the runner. No test server is bundled with the application.

## Local validation at publication

The candidate suite passes 153 tests with one intentional Linux-only skip on Windows (Core 11, Data 8, Sync 4, Integration 88 passed/1 skipped, UI 42). Formatting and redacted secret scanning pass. Standalone Radicale runs pass both DAV profiles including invalid-credential rejection. Existing non-security analyzer warnings remain visible. New remote CI results will be recorded separately.

The successful synthetic native probe also emitted a Chromium window-class cleanup diagnostic (error 1412) on exit. Native disposal/repeated-window behavior remains part of S1 validation; the diagnostic is not treated as proof of safe lifecycle cleanup.

## First validation-branch CI run

Commit d2b255a was published on the owner-approved `codex/remaining-work` branch. [Run 41129610399](https://github.com/ckimaita/waraka/actions/runs/41129610399) passed Windows, macOS, Ubuntu, secret scanning and the pinned Nextcloud DAV job. The Linux Radicale runner failed with a premature HTTP connection close; its local Windows run passed. Follow-up keeps loopback traffic off proxies and captures server-side diagnostics rather than suppressing the failure. Both independent server implementations now have successful protocol round trips, but production discovery/provider integration and Linux runner reliability still gate S2 completion.

Follow-up reply handling recovers cached RFC Reply-To/To/Cc/Message-ID metadata offline and rejects incomplete JSON metadata. If original recipients are unavailable, Reply All shows a persistent localized notice rather than silently claiming complete recipients. This follow-up has 154 passing local tests and one intentional skip; its remote result is recorded by its own commit/run.

## Follow-up validation and startup work

[Run 41130675441](https://github.com/ckimaita/waraka/actions/runs/41130675441) for commit 20e082a again passed Windows, macOS, Ubuntu, secret scanning and Nextcloud. Radicale on Linux still failed with a premature HTTP response close despite disabling proxies. Its cause remains under investigation; no retry or suppressed failure establishes acceptance.

Deferring Attachments/Storage view construction and discovery-only DNS/public-suffix initialization improves three repeated fresh-process startup observations to 3,001.46 / 2,192.84 / 2,179.39 ms, with working sets 165,007,360 / 162,979,840 / 163,729,408 bytes. The median is approximately 40% lower than the earlier 3,654.99 ms baseline, but still misses the two-second target. OS caches were not flushed and the first observation includes host-initialization noise. Lazy page commands retain a tested keyboard path before first navigation. This is diagnostic evidence, not cold-start certification.

The owner confirmed PNG/JPEG-only embedded attachment previews for the first Windows release (ADR 0012). PDF and other formats use explicit Save/Open. Broader codecs are deferred; existing PNG/JPEG resource-limit and native/large-data checks remain required.

Follow-up startup changes passed the full local suite: 154 tests passed and one platform-specific test skipped. Existing non-security analyzer warnings remain visible.
