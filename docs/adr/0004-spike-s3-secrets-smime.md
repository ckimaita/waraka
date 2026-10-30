# ADR 0004: S3 secret store and S/MIME key storage

- **Status:** Direction approved; OS integration prototype still required
- **Date:** 2026-10-28
- **Spike:** S3

## Evidence

NuGet search returned fragmented platform-specific candidates for Windows credentials, macOS Keychain, and Linux Secret Service. No single candidate was established as a maintained, all-platform implementation with the required headless Linux behavior. MailKit/MimeKit remains the selected MIME/S/MIME library, but certificate and private-key storage is separate from MIME processing.

## Decision

Implement and test an `ISecretStore` abstraction in `App.Platform` with platform-native adapters: Windows Credential Manager/DPAPI, macOS Keychain, and Linux Secret Service. Store only opaque references in SQLite. The Linux adapter must return a clear localized error when Secret Service is unavailable; tests must cover headless behavior without writing secrets to files or logs. The owner approved this direction.

## Required follow-up

Prototype store/retrieve/delete on Windows, macOS, and Linux, then validate S/MIME signing and verification using keys retrieved through the abstraction. Keep the library choice OPEN until native dependencies, failure modes, and license are documented.

## Implementation follow-up (2026-10-29)

Windows Credential Manager and verified legacy DPAPI migration now have local integration evidence. Native macOS Keychain and Linux Secret Service adapters are implemented but not executed on this Windows host. The predictable portable fallback fails closed. Native capacity/failure behavior, macOS/Linux execution and S/MIME key use still require S3 validation (ADR 0009).

## Owner scope decision (2026-10-30)

V1 certificate scope is imported personal `.p12`/`.pfx` software certificates. Smartcards and hardware tokens are deferred beyond v1 (owner decision, ADR 0012). This does not select the private-key storage implementation or close native signing/decryption validation.

## Execution evidence (2026-10-30)

A Windows generated-certificate test now passes native current-user PKCS#12 import, MimeKit signing, cryptographic verification with separate untrusted-chain rejection, encryption and decryption. Only the generated key/certificate is removed; no trusted root is installed. Production certificate management/trust UX remains unimplemented; other-OS key integration remains open. See ADR 0014.
