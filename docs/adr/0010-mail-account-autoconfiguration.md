# ADR 0010: Email-address-based account autoconfiguration

Date: 2026-10-29

Status: **DECIDED** product direction (owner request); **DEFAULT** discovery and security policy below. M1 implementation now exists; cross-platform/provider acceptance remains open. See [ADR 0011](0011-mail-setup-and-attachments-implementation.md).

## Context and decision

ACC-6 adds Thunderbird-compatible provider autoconfig and ISPDB discovery to account setup. An email address should yield editable proposed IMAP/SMTP settings without requiring the user to know server names. Discovery is advisory: a record does not establish account ownership, valid credentials, or a working connection. Manual setup remains available from the first screen.

Use the documented version 1.1 XML format. Populate supported server, port, TLS, authentication and username fields; resolve `%EMAILADDRESS%`, `%EMAILLOCALPART%` and `%EMAILDOMAIN%` locally. Preserve supported alternatives for review. Existing Graph-only M365 routing takes precedence; POP3, EWS and legacy Exchange are not added to scope.

## Default discovery policy

Try candidates in this priority order, stopping on a usable supported configuration:

1. `https://autoconfig.<email-domain>/mail/config-v1.1.xml`.
2. `https://<email-domain>/.well-known/autoconfig/mail/config-v1.1.xml`.
3. `https://autoconfig.thunderbird.net/v1.1/<email-domain>`.
4. Provider autoconfig at the MX provider's registrable domain.
5. ISPDB for that MX provider domain.
6. Manual settings if discovery yields no usable result.

Derive the MX provider domain using a validated public-suffix-aware strategy, never by assuming the last two labels form the domain. DNS resolution, redirects and requests have bounded work, cancellation and timeouts. Use HTTPS only; this is a deliberate restricted subset of upstream discovery. Validate and bound redirect destinations, reject local/private network destinations for automatic HTTP discovery, and do not bypass certificate errors. Private-server users retain manual setup.

Treat XML as untrusted: cap response size and parsing complexity, disable DTDs/external entities, validate hostnames/ports and supported TLS/authentication combinations, and never follow embedded documentation or OAuth URLs automatically. Authentication metadata must use the application's validated provider configuration. A password authentication mechanism is acceptable over required TLS; its name alone does not justify disabling it or weakening transport protection.

## Privacy and interaction

ACC-6 creates a narrow exception to the server-only network policy for setup discovery: provider endpoints, DNS and domain-only Thunderbird ISPDB requests. Explain that lookup in the setup screen. Omit the optional full-address query parameter from provider requests too. No discovery request contains credentials or tokens; no address, domain or returned server details enter logs. Manual setup bypasses discovery. No periodic lookup or bulk ISPDB synchronization is introduced.

Show provenance and editable settings before any connection/authentication attempt. Only the user's accepted settings proceed to connection validation and account persistence. Discovery has no secret-store access. Any cache stores domain templates with provenance/expiry in existing SQLite, excluding resolved per-user values and secrets; cache implementation details remain to be validated.

## Delivery and evidence

Add controlled HTTP/DNS fixtures for precedence, MX fallback, placeholders, supported authentication, hostile XML, redirects, TLS failures, cancellation and no-match/offline outcomes. Assert request/log privacy and that discovery alone neither authenticates nor creates an account. Headless tests cover localized, accessible keyboard setup, review and manual fallback. Validate interoperability with controlled providers before marking ACC-6 complete.

The original decision did not select a library or dataset. The implementation follow-up uses DnsClient 1.8.0 and a pinned offline Public Suffix List for MX-domain handling; versions, provenance and licenses are recorded in `docs/licenses.md` and ADR 0011. No Thunderbird source or ISPDB snapshot is bundled. Provider-hosted discovery, direct/MX ISPDB fallback, local placeholders, manual review and connection validation have controlled tests; real-provider and platform acceptance remain outstanding.

## Sources

- [Thunderbird autoconfig repository and license](https://github.com/thunderbird/autoconfig)
- [Provider discovery and MX fallback](https://github.com/thunderbird/autoconfig/wiki/The-autoconfig-file)
- [ISPDB lookup service](https://github.com/thunderbird/autoconfig/wiki/The-ISP-database)
- [XML format and supported fields](https://github.com/thunderbird/autoconfig/wiki/Autoconfig-file-reference)
