# ADR 0012: Launch platforms, languages and initial S/MIME certificate scope

- **Status:** DECIDED by owner; implementation acceptance outstanding
- **Date:** 2026-10-30
- **Related spikes:** S1, S2, S3, S5, S6, S7

## Decision

The first release targets Windows 11 on 64-bit Intel/AMD (x64). macOS and Linux follow in later releases; cross-platform architecture remains a requirement. Windows x86 (32-bit) and ARM64 are not selected release targets. The initial performance reference is the owner’s development PC; record its CPU, RAM, storage, OS build and test conditions with measurements. The exact minimum Windows 11 servicing/build baseline remains to be established during compatibility validation. Validate S1/S3/S6 on Windows before the first release and on each additional target before its release.

Launch with English (en-US), Spanish, French and Swahili. Existing Arabic, Japanese and Russian resources remain pipeline test fixtures. Use neutral Spanish (`es`), French (`fr`) and Swahili (`sw`) resources, contributed and reviewed through Git. Human language review remains required before launch; reviewer assignment and complete reviewed translations remain outstanding.

V1 S/MIME supports imported personal software certificates in `.p12`/`.pfx` form. Smartcards and hardware tokens are deferred beyond v1. Signature verification, compose signing/encryption and trust-state requirements remain in force.

S2 will use controlled Radicale and Nextcloud servers first. Hosted-provider priorities remain open. This selects the interoperability test matrix, not the DAV transport implementation or a completed test result.

For the first Windows release, embedded attachment previews are limited to PNG and JPEG. PDF and all other formats use explicit Save/Open. Additional image codecs require a later decision supported by codec and resource-limit tests. Existing PNG/JPEG decoding still requires bounded-resource and native acceptance checks.

Embedded PDF preview is deferred beyond the first Windows release. PDFs initially use the explicit safe external-open workflow. S7 remains open for later preview adoption; no PDF library is selected.

The supported minimum main-window size for the first Windows release is 1024×768 logical pixels. Smaller responsive layouts are best effort. Validate scaling, keyboard access and core workflows at the supported minimum; existing implementation breakpoints and the 640×480 shell setting do not establish compliance.

## Consequences and remaining evidence

Complete and review the launch translations, validate placeholders/plurals and exercise language switching and text expansion. Keep broader RTL/CJK pipeline coverage even though those fixture languages are not launch targets.

S3 must establish secure per-platform private-key storage and prove MimeKit signing/decryption with imported keys. Import passwords and private keys must never enter SQLite, logs or ordinary configuration files. Software-certificate scope does not imply storing whole certificate bundles as credential blobs or selecting an untested key API.

The owner clarified Windows x64 and Windows-first release sequencing. This changes the previous simultaneous three-platform v1 scope; it does not close S1/S3/S5/S6 or claim cross-platform validation.
