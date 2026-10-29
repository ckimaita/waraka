# M0 spike status

| Spike | Result | Status |
|---|---|---|
| S1 HTML webview | Managed Avalonia webview candidate found; desktop native behavior not proven | Proposed ADR; cross-platform prototype required |
| S2 CalDAV/CardDAV | No broadly suitable maintained client identified | Proposed custom-client direction; two-server round trip required |
| S3 Secret/S/MIME storage | No single all-platform candidate established | Proposed OS adapter abstraction; three-OS prototype required |
| S4 Compose editor | Rich editor candidate exists, but required behavior is unverified | Proposed plain-text fallback; editor evaluation required |
| S5 Localization formatter | SmartFormat.NET is compatible with .NET 10 through net8/netstandard assets | Proposed candidate; plural and workflow tests required |
| S6 FTS5/performance | 100,000-row synthetic FTS search P95 was 4.49 ms locally | Proposed SQLite direction; production schema and virtualization remain |

Detailed records are in `docs/adr/0002-spike-s1-html-webview.md` through `docs/adr/0007-spike-s6-search-performance.md`.
