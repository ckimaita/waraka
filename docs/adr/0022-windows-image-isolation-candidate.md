# ADR 0022: Windows image isolation candidate

Date: 2026-11-01. Status: DEFAULT candidate for production implementation; S10 remains open for unvalidated surfaces/platforms.

## Decision and evidence

Use a no-capability Windows AppContainer plus Job Object as the candidate boundary for the first Windows image worker. The executable spike demonstrates selected filesystem, process, TCP, CPU, memory, deadline and recovery constraints; see [S10 evidence](../s10-windows-image-isolation-spike-2026-11-01.md). Mere child-process separation is insufficient. Do not fall back silently to in-process decoding after a sandbox failure.

This selects an implementation direction, not production adoption. Issue #31 must implement bounded input/output/concurrency, cancellation, approved codecs/delegates, packaging and full threat-fixture acceptance. Production remains the existing bounded in-process implementation until that work is delivered and documented. Browser/CID decoding requires separate assessment. No claim of equivalent macOS/Linux constraints is made; those candidates require evidence and a follow-up decision before their releases. Existing PNG/JPEG-only product scope remains unchanged.
