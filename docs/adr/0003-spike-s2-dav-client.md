# ADR 0003: S2 CalDAV/CardDAV client strategy

- **Status:** Proposed; owner-approved candidate under interoperability validation
- **Date:** 2026-10-28
- **Spike:** S2

## Evidence

NuGet search did not identify a broadly adopted, maintained cross-platform CalDAV/CardDAV client suitable for the documented requirements. The owner identified [WebDAVClient](https://github.com/saguiitay/WebDAVClient) for evaluation. Its repository describes a modern async .NET client, MIT license, .NET 8/.NET 10 support, typed WebDAV APIs, and RFC 6578 collection synchronization support. It is generic WebDAV rather than a complete CalDAV/CardDAV domain client, so calendar/contact REPORT bodies and discovery still need to be adapted and tested.

## Decision

Retain the `ICalendarProvider` and `IContactsProvider` abstractions and evaluate WebDAVClient as the transport foundation. Keep CalDAV/CardDAV discovery, REPORT handling, sync-token/ctag/etag mapping, iCalendar/vCard parsing, and capability reporting in `App.Dav`. Fall back to a thin `HttpClient` implementation for protocol features the library does not expose. The implementation must preserve raw iCalendar/vCard text.

## Required follow-up

Run create/update/delete and incremental-sync round trips against at least two real DAV servers, including discovery and authentication. Do not mark T-13 decided until those tests pass and the license/maintenance review is recorded.

## Owner validation scope (2026-10-30)

The owner selected controlled Radicale and Nextcloud servers for the first interoperability tests (ADR 0012). Hosted-provider priorities remain open. Discovery, authentication, CRUD, ETag preconditions, incremental updates and deletions must be exercised; server selection alone does not close S2.

## Execution evidence (2026-10-30)

A standalone WebDAVClient 3.3.0 spike passes candidate PROPFIND and CalDAV/CardDAV CRUD/ETag/update/deletion sync-token requests against Radicale 3.9.0 locally. Nextcloud 33.0.10 CI is authored but not yet executed. Manual fixture homes do not prove production discovery; App.Dav remains unimplemented. See ADR 0014.

Nextcloud 33.0.10 passed both DAV protocol profiles in validation-branch run 41129610399. The local Windows Radicale run also passes, while the Linux runner requires a connection-close fix/diagnostics. These results meet the two-implementation CRUD/precondition/delta subgate; discovery and production provider acceptance remain open.
