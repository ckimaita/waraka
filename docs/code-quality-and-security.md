# Code quality and security checks

Owner-approved tooling, 2026-10-30. No CodeQL subscription, hosted scanner or source upload is required.

## Run locally

Install .NET SDK 10.0.100 (or a servicing patch in that feature band) and Gitleaks CLI 8.30.1. From PowerShell:

```powershell
./scripts/check-quality.ps1 -GitleaksPath /absolute/path/to/gitleaks
```

The script stops on failed restore/audit, build, formatting, tests or either secret scan. `-SkipTests` is available for quick iteration; the full suite is required before review. SDK telemetry and Avalonia build telemetry are disabled in the script and CI. NuGet restore contacts package/advisory sources; application runtime network policy is unchanged.

To apply whitespace formatting, run `dotnet format whitespace Mailtree.slnx --no-restore`. CI verifies whitespace without rewriting files. Naming/code-style suggestions are configured in `.editorconfig`; not every suggestion is a release gate.

## Policy

- SDK .NET analyzers use the pinned `10.0-recommended` rules. Nullable warnings, Security-category diagnostics and regex timeout rule S6444 fail builds. Other quality findings remain visible warnings while the existing backlog is addressed; there is no blanket suppression or claim of a warning-free baseline.
- SonarAnalyzer.CSharp 10.35.0.4138 runs as a private build dependency across the solution, including tests. This standalone analyzer is not Sonar's full commercial taint-analysis engine.
- NuGet Audit explicitly checks all direct/transitive dependencies and reports low or higher advisories. High/critical advisories and audit-source retrieval failures fail restore. Moderate/low advisories require triage. Exceptions require a specific advisory, justification and review; do not disable auditing globally.
- Gitleaks CLI 8.30.1 scans full Git history and the current working tree with default rules and redacted output. Only generated output/tool directories are excluded. No source fixture exceptions are currently needed. Redaction prevents discovered secret values from appearing in normal scan output.
- GitHub Actions downloads the pinned Linux scanner archive and checks its committed SHA-256 before execution. It uses the CLI directly, without the separately licensed Gitleaks Action or GitHub Security dashboard. Any finding fails the job; history findings require remediation even if removed from the latest tree.

## Initial evidence and remaining work

The initial history scan covered 14 commits with no secrets found. The initial directory scan detected the downloaded Gitleaks README's own example secrets in ignored build artifacts; generated/tool directories were then excluded explicitly. This is not a source-code allowlist.

Analyzer onboarding exposed existing maintainability warnings, including cancellation/disposal ownership, empty exception handlers, complexity, culture-sensitive formatting, logging cost and test conventions. Review and fix these in focused changes; visible warnings are not evidence of security approval. Regex findings in log redaction, HTML text fallback and MIME part validation were addressed with bounded non-backtracking matching; redaction fails closed on timeout.

These checks complement tests and review of HTML sanitization/CSP, OAuth/state/PKCE, discovery destinations, untrusted attachment bounds, OS key storage and PII-free logs. Native codecs/WebView runtime vulnerabilities and business-logic flaws need separate review. CI definitions do not establish that remote jobs have run.

Tool upgrades must update pins/checksums, review changed rules and licenses, and rerun the complete checks. See [license register](licenses.md).

### Local validation result (2026-10-30)

The complete `check-quality.ps1` run passed on Windows: restore/audit, analyzer build, whitespace verification, 133 tests passed and one intentional Linux-only skip, and both redacted Gitleaks scans passed. The build reported 249 distinct existing non-security warning locations (498 log entries because MSBuild repeats its summary). No warnings were blanket-disabled. Initial whitespace normalization touches existing C# files throughout the solution. Remote CI has not been executed for these changes.
