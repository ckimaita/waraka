# S10 Windows image isolation evidence

Date: 2026-11-01. Scope: Windows candidate spike, not production adoption.

`spikes/App.ImageIsolationSpike` launches a no-capability AppContainer through a suspended process, assigns a kill-on-close Job Object before resuming, and grants only payload read/execute and private output access. It uses an explicit environment allowlist, a 256 MiB private-commit budget, five-second process CPU quota, one-process limit and bounded wall deadline. Native declarations were checked against the installed Windows SDK and Microsoft API documentation. No new packages are used.

The synthetic run in `artifacts/s10-appcontainer-probe.json` passed: outside-file reads/writes and child creation were denied; the loopback TCP attempt failed while the parent positive control connected and no child connection arrived. CPU exhaustion terminated the child; the 384 MiB allocation failed; abnormal exit was observed; a child that entered its wait was killed at deadline. Valid PNG and JPEG decoded, malformed PNG was rejected and the next valid decode succeeded. The temporary AppContainer profile was removed.

This validates these fixtures, not all network protocols, all filesystem namespaces or resistance to a hostile local administrator. Initial setup exposed required Windows environment and copied-file ACL constraints; the harness was corrected rather than weakening the restrictions. Only generated synthetic files were used.

Production previews still use the existing in-process bounded decoder. Issue #30 remains the production integration work: protocol/input/output/concurrency limits, cancellation, codec/delegate restrictions, deployment/signing, fallback policy and adversarial corpus acceptance. CID/browser decoding is a distinct surface. macOS/Linux restriction designs and native evidence remain required before their releases. S10/#13 remains open for those unproven boundaries; no blanket isolated-preview claim is made.
