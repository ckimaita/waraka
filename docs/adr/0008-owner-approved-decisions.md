# ADR 0008: Owner-approved product and implementation directions

- **Status:** Accepted
- **Date:** 2026-10-29
- **Scope:** M0 decisions

## Decisions

The owner approved the following directions:

- T-04: use CommunityToolkit.Mvvm, Microsoft.Data.Sqlite, and a thin SQL mapper.
- T-20: retain the `IMessageRenderer` boundary and the documented sanitized, script-free, remote-content-blocked HTML policy; concrete WebView selection still requires cross-platform validation.
- T-15: use an `ISecretStore` abstraction with OS-specific adapters and a clear Linux Secret Service failure path.
- T-21: use plain-text compose with optional HTML; rich editing is not required for v1.
- T-31: use SmartFormat.NET as the plural-formatting candidate behind the localization service.
- T-13: investigate WebDAVClient as the generic DAV transport foundation, with Mailtree-specific CalDAV/CardDAV behavior remaining in `App.Dav`.
- T-20: use `Avalonia.Controls.WebView` as the WebView candidate, subject to the cross-platform prototype.
- T-08: use a proprietary application license; defer distribution, signing, and auto-update decisions.
- T-15: use platform-native secret-store adapters.
- Q3–Q10: accept the recommendations recorded in `docs/decision-register.md`; mobile, messaging channels, PGP, Google calendar/People APIs, SQLite encryption, attachment content search, protocol counter-proposals, dark theme, contact merge/dedupe, and telemetry remain deferred as documented.

## Product identity

- Application name: **Waraka**.
- Organization: **Byte 10**.
- Organization website: **Byte10.com**.
- Bundle identifier: `com.byte10.waraka`.

## Remaining decisions

Distribution, signing, auto-update, and release-channel policy remain deferred. The concrete OS secret-store adapters and WebView still require platform prototypes and security review.
