# ADR 0013: Local and CI quality/security checks

- **Status:** DECIDED — owner requested implementation
- **Date:** 2026-10-30

## Decision

Use the SDK .NET analyzers, SonarAnalyzer.CSharp, NuGet Audit and Gitleaks CLI without CodeQL or a hosted analysis service. Pin the SDK feature band, analyzer version and scanner archive/checksum. Share analyzer/audit policy in Directory.Build.props and formatting rules in .editorconfig. Keep tooling out of runtime dependencies.

Builds gate nullable/security findings and missing regex timeouts. Restore gates high/critical dependency advisories and advisory retrieval failures. Whitespace checks, tests and redacted history/worktree secret scans gate CI. Keep existing non-security analyzer findings visible as warnings; address them in focused reviews instead of blanket suppression. No unsupported claim of full commercial taint-analysis coverage is made.

Run on pushes, pull requests, manual dispatch and weekly schedules so newly published dependency advisories can be detected without a source change. Existing native three-OS tests remain useful even though Windows 11 x64 ships first. Publishing/running workflows still requires repository access and is separate from authoring them.

## Evidence and operations

Current stable package/release metadata, upstream licenses and scanner checksums were inspected. The source-available Sonar license is recorded separately from the MIT scanner license. See [quality/security policy](../code-quality-and-security.md) for commands, rule scope, initial findings and limitations, and [license register](../licenses.md) for exact pins.
