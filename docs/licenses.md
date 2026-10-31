# Mailtree dependency license register

This is an initial register for dependencies selected or evaluated during M0. It must be reviewed before distribution. Versions were queried from NuGet on 2026-10-28; package licenses and native assets must be rechecked when versions change.

| Package | Version | License | Role | Status / verification note |
|---|---:|---|---|---|
| Avalonia | 12.1.4 | MIT | UI framework | Selected by T-03; verify platform assets and webview strategy in S1. |
| Avalonia.Desktop | 12.1.4 | MIT | Desktop platform integration | Selected by T-03; verify Windows/macOS/Linux support. |
| Avalonia.Themes.Fluent | 12.1.4 | MIT | Fluent theme | Selected by T-03. |
| Avalonia.Controls.WebView | 12.1.1 | MIT | Selected HTML mail WebView candidate | Selected by T-20; validate desktop platform support before production use. |
| MailKit | 4.18.2 | MIT | IMAP/SMTP/MIME | Selected by owner; review security advisories before each release. |
| NodaTime | 3.3.7 | Apache-2.0 | Time model | Selected by owner; required for domain and storage time handling. |
| Ical.Net | 5.2.3 | MIT | iCalendar parsing and recurrence | Selected by owner; time-zone and RRULE behavior must be validated in calendar work. |
| Magick.NET-Q8-AnyCPU | 15.0.0 | Apache-2.0 | Image decoding and thumbnails | Selected by owner; native assets and resource limits require validation. |
| BusyBee | 0.0.3 | Apache-2.0 | In-memory background job execution | Selected by owner and verified in T-10; it is not a durable queue. |
| Microsoft.Extensions.Hosting | 10.0.14 | MIT | Generic Host and DI | Default platform choice; verify transitive packages with the final target framework. |
| Serilog.Extensions.Hosting | 10.0.0 | Apache-2.0 | Logging integration | Default logging provider; redaction remains an application responsibility. |
| Serilog.Sinks.File | 7.0.0 | Apache-2.0 | Rolling file logs | Default logging sink; verify current stable metadata before release. |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | MVVM toolkit | Owner-approved T-04 direction. |
| Microsoft.Data.Sqlite | 10.0.14 | MIT | SQLite access | Owner-approved T-04 direction; confirm FTS5 on all three OSes. |
| HtmlSanitizer | 9.2.1039 | MIT | HTML sanitization candidate | Provisional candidate for S1/T-20; verify maintenance and security history. |
| SmartFormat.NET | 3.6.2 | MIT | Plural-capable localization formatting | Owner-approved T-31 candidate; verify plural behavior and translator workflow. |
| WebDAVClient | 3.3.0 | MIT | Generic WebDAV transport candidate | Owner-approved S2 candidate; verify CalDAV/CardDAV REPORT and sync behavior before production use. |

## Audit-remediation dependency additions (2026-10-29)

| Package | Version | License | Verification and use |
|---|---:|---|---|
| Avalonia.Headless | 12.1.4 | MIT | NuGet stable metadata and official headless testing API inspected; managed net8/net10 assets; actual views hosted in tests. No native engine certification is implied. |
| AngleSharp | 1.7.2 | MIT | HtmlSanitizer's declared/resolved parser dependency, centrally pinned; managed DOM/parser APIs inspected. This is the tested dependency version, not a claim of newest transitive release. |
| AngleSharp.Css | 1.0.2 | MIT | HtmlSanitizer's declared/resolved CSS dependency, centrally pinned; arbitrary mail CSS is disabled by application policy. |
| SmartFormat | 3.6.2 | MIT | Implementation dependency of approved SmartFormat.NET 3.6.2, centrally pinned; en/ru/ar plural rules exercised in tests. |
| Serilog | 4.4.0 | Apache-2.0 | Existing central pin; logging-wide privacy sink now wraps file output. |
| Microsoft.Extensions.DependencyInjection | 10.0.14 | MIT | Existing central pin; host/data/test composition. |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT | Existing test infrastructure pin. |
| xunit | 2.9.3 | Apache-2.0 | Existing test infrastructure pin. |
| xunit.runner.visualstudio | 3.1.4 | Apache-2.0 | Existing test runner pin. |
| coverlet.collector | 6.0.4 | MIT | Existing coverage infrastructure pin. |

HtmlSanitizer 9.2.1039 is now referenced by App.Mail and SmartFormat.NET 3.6.2 by App.UI; the rows above supplement their existing license records. Their APIs were checked against package documentation/source. The NuGet vulnerability query for the complete resolved solution graph reported no known vulnerable packages on 2026-10-29. Native WebView, Keychain, and Secret Service validation and final distribution review remain separate obligations. Linux uses the system-provided secret-tool/libsecret program; no libsecret native binary is bundled here.

Build telemetry is opted out in CI using the documented `AVALONIA_TELEMETRY_OPTOUT=1` and `DOTNET_CLI_TELEMETRY_OPTOUT=1` environment variables. Use these settings for local builds as well; no unrecognized MSBuild opt-out properties are relied on.

## Mail setup and imaging implementation (2026-10-30)

| Dependency/data | Pin | License | Verification/use |
|---|---|---|---|
| DnsClient | 1.8.0 (stable, 2024-07-01) | Apache-2.0 | NuGet metadata and upstream API/source inspected; managed DNS/MX queries using network-configured resolvers. No native binary bundled. |
| Magick.NET.Core | 15.0.0 | Apache-2.0 | Transitive imaging API centrally pinned; installed NuGet license/API metadata inspected. |
| Magick.NET-Q8-AnyCPU | 15.0.0 | Apache-2.0 | Existing owner-approved pin now referenced by App.Imaging; stable NuGet version rechecked. Raster/resource-limit tests execute locally on Windows; other native RIDs remain CI validation work. |
| Public Suffix List | `2026-10-28_13-15-55_UTC`, commit `9dfbe81931367b3f0af21035c36ae7eeb830dd88` | MPL-2.0 | Unmodified data snapshot at `src/App.Mail/Accounts/Resources/public_suffix_list.dat`, downloaded from the official source on 2026-10-29. Original license/source header retained. SHA-256 `1f96bae40adfc22ca2474d7c0099bbcfcb25aefd3e2547b5c2147c0dd2e3ebd9`. This is suffix data, not an ISPDB provider snapshot. |

[Public Suffix List source](https://publicsuffix.org/list/public_suffix_list.dat) and [MPL-2.0 terms](https://www.mozilla.org/MPL/2.0/). Preserve the file's notice and source availability when distributing it. No runtime list download occurs. ImageMagick's native codec notices remain part of the later distribution review.

The complete resolved solution's NuGet vulnerability query on 2026-10-30 reported no known vulnerable packages. This is a point-in-time advisory check, not a security certification.

## Thunderbird autoconfiguration reference

[Thunderbird autoconfig / ISPDB](https://github.com/thunderbird/autoconfig) is an external protocol/data reference for ACC-6 and ADR 0010. Its repository declares MPL-2.0. The implementation queries its hosted service; no Thunderbird source or ISPDB database snapshot is bundled. Before redistributing upstream provider files, record the exact revision, included files, license notices and applicable redistribution obligations. The separately bundled Public Suffix List is recorded above.

## Additional libraries evaluated, not dependencies (2026-10-30)

| Library | Observed version/revision | License finding | Disposition |
|---|---|---|---|
| PdfLibCore | Stable 2.5.0 (2023-04-12); source `6b155b257e49ac02da2bc33f52c4f199d50cf5bf` | MIT wrapper; native PDFium and its third-party notices require separate verification | Candidate for S7 only; not referenced or bundled. Native update/ABI/security and resource-bound evidence required. |
| OutSystems/WebView | WebViewControl-Avalonia 3.120.14 (2026-10-30); source `7bf6ba4275e572515d58f932bd46c7cc459ce6b4` | Apache-2.0 repository; CEF/Chromium/CefGlue and native notices would need their own inventory | Not adopted; retain the selected native WebView. |
| SaverinOnRails/AvaloniaCalendarView | Source `44f254b87ed8f8e1e7f6d858938a46189335cf4e`; no exact-name NuGet package located | No explicit license file/project declaration found in inspected source; GitHub license metadata empty | Excluded; do not incorporate source without explicit licensing and reassessment. |

Evidence and exact source/package links: [library evaluation](library-evaluation-2026-10-30.md). These entries are assessment records, not distribution approvals or package additions.

## Verification checklist

### Controlled interoperability tooling (2026-10-30)

- WebDAVClient 3.3.0: MIT, installed package README/XML/notice inspected; referenced only by `spikes/App.DavSpike`, not the application provider. Uses its v3 `DavClient` PROPFIND API. Existing central pin remains unchanged.
- Radicale 3.9.0: GNU GPL v3, current PyPI metadata and installed configuration/source inspected; isolated development/CI server, never linked into or bundled with Waraka. Its Python dependencies remain in the test-only environment.
- Nextcloud server 33.0.10 Apache test image: AGPL-3.0 server; development/CI service only, not an application dependency. Fixed image digest `sha256:5ded1127972ea84c29792215f0621c71929ed315cc47be946b489c7a1c1ad305` checked against Docker Hub metadata. Third-party container components remain separate from client distribution.

These server pins identify reproducible interoperability fixtures, not production server deployment recommendations.

### Development-only quality/security tools (2026-10-30)

| Tool | Pin | License | Use / verification |
|---|---|---|---|
| SonarAnalyzer.CSharp | 10.35.0.4138 | SONAR Source-Available License v1.0 | Current stable NuGet metadata and installed package license inspected. PrivateAssets=all; build-time analysis only, not an application runtime dependency. Source-available, not MIT/Apache; no hosted service or analyzer redistribution is introduced. [Source and terms](https://github.com/SonarSource/sonar-dotnet). |
| Gitleaks CLI | 8.30.1 | MIT | Upstream release and archive checksums inspected. Direct CLI, not the separate Gitleaks GitHub Action. Linux x64 SHA-256 `551f6fc83ea457d62a0d98237cbad105af8d557003051f41f3e7ca7b3f2470eb`; Windows x64 SHA-256 `d29144deff3a68aa93ced33dddf84b7fdc26070add4aa0f4513094c8332afc4e`. Not bundled with the application. [Source/license](https://github.com/gitleaks/gitleaks). |

Operational policy: [code quality and security](code-quality-and-security.md).

Before adding or upgrading a dependency, record its current stable version and release date, license, supported .NET and OS targets, native assets per RID, known security advisories, and a short ADR when it is core to the application. Do not enable trimming or NativeAOT in v1 because of native and reflection-heavy dependencies.

The application license is proprietary. Distribution, signing, and auto-update remain deferred. This register is not a distribution approval.

## S/MIME implementation dependency (2026-10-30)

| Package | Version | License | Use |
|---|---|---|---|
| System.Security.Cryptography.Pkcs | 10.0.14 | MIT | Explicit central pin of the existing transitive CMS dependency. NuGet stable metadata and MimeKit native signer API inspected; restrict signing to the end certificate to avoid issuer-chain retrieval. Windows generated-certificate integration evidence is recorded with ADR 0015. |

Ical.Net 5.2.3 (MIT), already centrally selected, is now referenced by App.Calendar. Stable NuGet metadata, package license and tagged v5.2.3 constructor/evaluation/serialization source were inspected before implementing the NodaTime codec. No additional calendar UI library is adopted.
