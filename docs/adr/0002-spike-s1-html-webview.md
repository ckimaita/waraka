# ADR 0002: S1 HTML mail webview

- **Status:** Candidate selected; cross-platform prototype still required
- **Date:** 2026-10-28
- **Spike:** S1

## Evidence

NuGet search found `Avalonia.Controls.WebView` 12.1.1. Its package contains `net8.0`, `net10.0`, browser, and Android assemblies, but this package inspection did not prove native desktop WebView2/WebKitGTK/WebKit availability or equivalent behavior on Windows, macOS, and Linux. Other candidates include CEF-based packages with larger native distribution footprints.

## Decision

Keep the rendering boundary as `IMessageRenderer`. The S1 prototype must render representative newsletters on all three desktop OSes, enforce script-off/CSP/remote-content policy, sanitize HTML, rewrite `cid:` images, and verify link handling before a concrete webview package is approved. The owner approved this direction.

## Consequence

T-20's rendering boundary and `Avalonia.Controls.WebView` candidate are owner-approved (ADR 0008); final platform suitability remains unverified. The package candidate is compatible with the .NET 10 solution at the managed-assembly level, but native behavior and licensing validation are not yet established. Candidate approval does not close S1.

## Implementation follow-up (2026-10-29)

The remediation adds a NativeWebView host, independent CSP at renderer/host boundaries, URL confirmation, bounded raster CID images, persisted remote-content controls, and text fallback (ADR 0009). Parser/headless tests do not complete the required three-OS native newsletter corpus/security prototype.

## Execution evidence (2026-10-30)

Native Windows probing exposed and corrected the misplaced probe flag, missing compatibility manifest and hidden text fallback. Readable fallback is natively observed. HTML/newsletter/security acceptance remains open; see ADR 0014.
