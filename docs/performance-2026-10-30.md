# Production-schema performance evidence

Measured locally on Windows during the 2026-10-29/30 implementation session. This supersedes the earlier simplified two-column FTS spike as storage-query evidence, not as whole-app certification.

`spikes/App.PerformanceSpike` creates a temporary database through migrations 1–3 and inserts 100,000 synthetic messages with bodies. It queries the production `MessageRepository`, including the account join/date ordering, then updates flags, deletes messages, checks the FTS index and reopens the schema. Twenty measured searches follow five warmups; each returns up to 100 rows.

| Measurement | Result |
|---|---:|
| Seed time | 15.09 s |
| Mean search | 21.18 ms |
| P95 search | 23.35 ms |
| First 100-message folder page | 2.08 ms |
| Flag updates, deletion and FTS integrity check | 928.69 ms |
| Reopen/schema check | 0.41 ms |
| Database file | 45,731,840 bytes |
| Benchmark process working set | 46,739,456 bytes |

Reproduce with `dotnet run --project spikes/App.PerformanceSpike -c Release`. CI writes a JSON report using `-- --output TestResults/performance.json`.

The measured search meets the default 200 ms target for this fixture. Hardware, warm-cache state, mail distribution and background work affect results. These figures do not establish desktop cold start, scrolling, overall application memory, attachment-heavy storage performance or concurrent server synchronization. S6 remains open for those checks.
