# ADR 0015: Windows S/MIME, Inbox IDLE and calendar foundations

- **Status:** DEFAULT implementation directions with controlled evidence; release acceptance remains open
- **Date:** 2026-10-30
- **Owner scope:** Linux Radicale investigation explicitly deferred; continue execution items 2–6

## Windows software certificates

Use CurrentUser/My for personal certificates and non-exportable persisted private keys. Validate a bounded PKCS#12 import ephemerally before persisting its first personal certificate; require the account email and appropriate certificate purpose. No root certificate is installed. Certificate selection for signing is explicit. Removal remains in Windows certificate management; import does not promote certificate trust.

Use MimeKit's native Windows signer with a SecureMailboxAddress fingerprint. Its generic CmsSigner(X509Certificate2) constructor attempts private-key export and is unsuitable for these non-exportable keys. Override native signer creation to include only the end certificate, preventing issuer-chain retrieval during signing. Pin the existing CMS dependency explicitly to System.Security.Cryptography.Pkcs 10.0.14 (MIT).

Separate cryptographic verification from certificate trust and sender identity. Verify SHA-256/384/512 signatures without implicit chain validation, then build a separate chain with certificate downloads disabled and revocation restricted to cached information. Missing revocation information is distinct from trusted verification. Received public signer certificates may be cached by MimeKit in the Windows AddressBook store, without trust-root installation.

Encryption requires an eligible certificate for every To/Cc/Bcc recipient and the sender. Other recipients require successful offline trust validation; absent or unknown trust fails closed. The sender's own imported personal certificate permits decryption of the Sent copy. Protected messages and attachments use the same existing bounded retrieval and sanitization paths. Unsupported platforms and unavailable keys never silently downgrade requested outgoing protection.

Persist the verification snapshot in the existing messages.smime_state column. Labels explicitly describe the state at download, not current trust revalidation. Revalidation on later opens, certificate lifecycle/error UX, real certificate-chain/provider interoperability and native UI/accessibility acceptance remain follow-up work. macOS/Linux private-key integration remains open for their later releases.

Generated-certificate tests prove import, native signing, self-encryption/decryption, tamper rejection, sender mismatch, missing recipient/key failure and idempotent import. An absent issuer with loopback AIA/OCSP request traps produces no certificate-network requests. Only fixture certificates/keys are removed; no test root is trusted.

## IMAP push hints and connection ownership

Keep durable polling authoritative. One independent Inbox IDLE watcher per configured account enqueues the ordinary account sync job on count, expunge or flag changes. Finish DONE before cancelling a TLS transport; bound protocol shutdown. Unsupported servers retain polling, configuration changes/removal stop watchers, and reconnect uses a delay with longer authentication backoff. IDLE is a wakeup optimization, not a replacement sync algorithm.

Limit account provider lifetimes to four concurrent leases, including its IDLE watcher. Waits are asynchronous/cancellable; release a slot exactly once after provider shutdown, including failures. This prevents an added watcher from creating unbounded per-account connections. Controlled TLS tests cover notifications, cancellation, polling fallback and job enqueueing; connection-pool tests cover saturation, account isolation and release. QRESYNC state and delta application remain unimplemented.

## Calendar boundary

Use the owner-selected iCal.NET 5.2.3 through a Core interface exposing only NodaTime values. Initially handle a single UID resource, including recurrence exceptions, preserving imported source verbatim. Expand only a bounded visible range with occurrence/unmatched-step/input limits and cancellation checks. All-day events retain LocalDate boundaries; floating times require an explicit viewer zone; recognized Windows zones map to IANA. Newly created ambiguous/nonexistent local times require correction rather than a silent choice.

Tests cover weekly DST transitions, all-day and partial-day overlap, EXDATE/RECURRENCE-ID, floating times, Windows zone mapping, verbatim unknown properties, cancellation and limits. The elapsed-time check operates between yielded occurrences and is not process isolation or a hard parser timeout. Broader hostile recurrence/custom VTIMEZONE handling must be evaluated before connecting untrusted calendar input to normal account sync. Calendar persistence, views, invites, reminders and DAV integration remain active work; this codec does not complete M4 or M5.

## Deferred Linux runner

The known Linux Radicale premature-response failure is preserved in the execution record. Its CI job runs only through the explicit workflow-dispatch input; Nextcloud, three-platform tests and secret scanning stay active. Deferral is neither a fix nor S2 acceptance.

## Mandatory HTML view boundary

The original CSP-only native host test observed a TCP connection for an iframe vector, with no HTTP request. The [pinned adapter callback](https://github.com/AvaloniaUI/Avalonia.Controls.WebView/blob/43d26d90312b338d1d82bd12b215c16b5f3fa195/src/Avalonia.Controls.WebView.Core/Win/WebView2/WebViewCallbacks.cs) exposes headers but does not apply mutated resource URIs or offer a public cancellation/response path through the wrapper. A tested speculative-preconnect flag was ineffective and was removed.

Require a Core IHtmlDocumentPolicy at the view boundary, implemented by the existing Mail sanitizer and supplied through the desktop's application resources. Run it on a worker before native loading; reject missing policy/failure/HTML above 2,097,152 characters to readable text. Discard stale results. Keep host CSP as another layer; do not assume it prevents every speculative connection. This uses the existing approved parser and does not introduce an HTML library into UI.

The guarded provider/host matrix passes 40 synthetic cases on WebView2/Blink 156.0.4314.50 with per-document DOM checks and zero loopback connections/HTTP requests. The probe's explicit view teardown exits without the previous error 1412. Normal-window lifecycle acceptance remains open. The owner keeps the real-newsletter corpus pending; this does not close all S1 acceptance.

## Encrypted draft policy (owner DECIDED)

Server autosave of encrypted drafts encrypts bodies and attachments to the selected personal certificate only. Intended recipient certificates are required when sending, not while composing incomplete addresses. Without a usable personal certificate, save locally and show a localized notice; never queue that revision as plaintext. Replies and forwards quoting decrypted content inherit encryption before autosave. Headers remain visible. Local compose data remains readable in SQLite under the existing local-storage decision. Switching protection on cannot retract earlier server copies or a previously started upload.

Stage each protected edit as local_only before encryption. A conditional account/revision update promotes only the matching encrypted result to protected_dirty; server acknowledgement promotes it to protected_clean. Repeated unchanged autosaves retain the existing ciphertext and revision. Outbox recovery creates or preserves the draft and cancels the reserved outgoing item in one transaction, keeping edited recovery drafts intact. Controlled tests cover self-encryption with incomplete recipients, local-only fallback, stable revisions, stale completion rejection, encrypted reply/forward inheritance and recovery rollback.
