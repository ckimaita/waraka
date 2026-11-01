# ADR 0018: YARA scanning direction

- Date: 2026-10-31
- Status: DECIDED by owner for YARA-based local scanning direction; integration details pending S19
- Requirements: SEC-2, SEC-5, SEC-9

The owner selected YARA and requested closure of S9 issue #12. Close that selection issue as superseded, not as completed implementation or validation. Do not reopen a general scanner-selection exercise. No dependency, binding or rule collection is installed by this decision.

S19 [#70](https://github.com/ckimaita/waraka/issues/70) owns remaining integration evidence: the precise YARA runtime and any YARA-X compatibility/maintenance considerations, verified .NET/native APIs and packaging, engine/ruleset licenses, trusted rule provenance and update policy, isolated bounded processing, and platform validation. YARA-X is not silently substituted for the owner's YARA choice; any proposed runtime change must be presented with evidence.

Move S9's outstanding behavior tests into S19 and scanner implementation [#30](https://github.com/ckimaita/waraka/issues/30): absent/disabled engine, detection/no-match, timeout/error, encrypted/unsupported files, changed content, engine/ruleset-version invalidation and content-bound verdict lifetime. Cover Windows first, then macOS/Linux before their releases. Rule integration [#71](https://github.com/ckimaita/waraka/issues/71) follows that evidence. Native OS handoff/security policy remains S8 and is not replaced by YARA.

No attachment/cloud upload is authorized. No-match is not clean; no scanner is a guarantee against malware. S9's closure must not mark SEC-2/5/9 implemented or bypass S19 validation.
