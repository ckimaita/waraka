# M0 spike status

| Spike | Result | Status |
|---|---|---|
| S1 HTML webview | NativeWebView host, sanitizer/CSP, text fallback and controlled policy tests implemented; three-OS engine behavior not proven | Proposed ADR; cross-platform prototype required |
| S2 CalDAV/CardDAV | No broadly suitable maintained client identified | Proposed custom-client direction; two-server round trip required |
| S3 Secret/S/MIME storage | Native Windows adapter/migration tested; macOS Keychain and Linux Secret Service source implemented | Windows evidence exists; macOS/Linux native prototype and S/MIME checks remain |
| S4 Compose editor | Plain text plus optional HTML selected; rich editing not required for v1 | Accepted (ADR 0005/0008); validate v1 draft/MIME/RTL/accessibility behavior; richer-editor evaluation is future work |
| S5 Localization formatter | SmartFormat.NET is compatible with .NET 10 through net8/netstandard assets | en/ru/ar plural and runtime resource tests pass; complete translations and translator workflow review remain |
| S6 FTS5/performance | 100,000-row synthetic FTS search P95 was 4.49 ms locally | Proposed SQLite direction; production schema and virtualization remain |

Detailed records are in `docs/adr/0002-spike-s1-html-webview.md` through `docs/adr/0007-spike-s6-search-performance.md`.
