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

## Verification checklist

Before adding or upgrading a dependency, record its current stable version and release date, license, supported .NET and OS targets, native assets per RID, known security advisories, and a short ADR when it is core to the application. Do not enable trimming or NativeAOT in v1 because of native and reflection-heavy dependencies.

The application license is proprietary. Distribution, signing, and auto-update remain deferred. This register is not a distribution approval.
