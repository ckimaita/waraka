# ADR 0001: Initial dependency candidates and repository target

- **Status:** Proposed
- **Date:** 2026-10-28
- **Scope:** M0 dependency baseline

## Context

The product documentation specifies a C#/.NET 10 and Avalonia desktop application. The repository initially contained a Visual Studio C++ scaffold, which the owner decided to replace with the documented .NET solution. The owner also requires central package management, license tracking, and dependency verification before use.

## Findings

- The installed environment contains .NET SDK 10.0.403 and .NET runtime 10.0.14.
- NuGet stable candidate versions were queried on 2026-10-28 for the platform, provider, time, imaging, logging, and hosting packages.
- `Ical.Net` stable candidate is 5.2.3; the newer 6.0.0-pre.1 package is prerelease and is not selected.
- BusyBee 0.0.3 is the documented in-memory job queue and must not be used as durable storage.
- HtmlSanitizer remains provisional for T-20/S1. CommunityToolkit.Mvvm, Microsoft.Data.Sqlite, and SmartFormat.NET are owner-approved directions subject to implementation validation.

## Decision

Create a central `Directory.Packages.props` with verified candidate versions. Packages for OPEN decisions are marked provisional and must not be referenced by production projects until the relevant ADR is accepted. Maintain license information in `docs/licenses.md`.

The C++ scaffold is retired and replaced by `Mailtree.slnx` with the documented .NET project boundaries.

## Consequences

- The repository now has a repeatable place for package versions before .NET projects are introduced.
- The dependency list is not a final architecture decision for T-20 or the concrete OS adapter choices in T-15.
- A follow-up ADR is required after each technical spike and before production use of provisional candidates.
- Native assets, OS support, security advisories, and final licenses must be rechecked before release.
