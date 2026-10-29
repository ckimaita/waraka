# ADR 0002: S1 HTML mail webview

- **Status:** Candidate selected; cross-platform prototype still required
- **Date:** 2026-10-28
- **Spike:** S1

## Evidence

NuGet search found `Avalonia.Controls.WebView` 12.1.1. Its package contains `net8.0`, `net10.0`, browser, and Android assemblies, but this package inspection did not prove native desktop WebView2/WebKitGTK/WebKit availability or equivalent behavior on Windows, macOS, and Linux. Other candidates include CEF-based packages with larger native distribution footprints.

## Decision

Keep the rendering boundary as `IMessageRenderer`. The S1 prototype must render representative newsletters on all three desktop OSes, enforce script-off/CSP/remote-content policy, sanitize HTML, rewrite `cid:` images, and verify link handling before a concrete webview package is approved. The owner approved this direction.

## Consequence

T-20 remains OPEN. The package candidate is compatible with the .NET 10 solution at the managed-assembly level, but platform behavior and licensing are not yet established.
