# ADR 0007: S6 SQLite FTS5 and search performance

- **Status:** Proposed; production-schema and virtualization validation still required
- **Date:** 2026-10-28
- **Spike:** S6

## Method

`spikes/App.PerformanceSpike` creates a temporary WAL-mode SQLite database, inserts 100,000 synthetic messages into an FTS5 table, and measures 20 warm `MATCH` queries after five warm-up queries. The benchmark uses Microsoft.Data.Sqlite 10.0.14 and disables pooling for deterministic cleanup.

## Result

On the local Windows development machine:

- Rows: 100,000
- Average search: 4.44 ms
- P95 search: 4.49 ms

This synthetic search result is below the product target of 200 ms, but it does not yet measure the final external-content schema, filters, joins, attachment-name search, concurrent sync activity, memory use, or Avalonia list virtualization.

## Decision

Retain SQLite FTS5 as the search direction. The result supports proceeding with the store prototype, not declaring the full performance target complete. Add production-schema query-plan and virtualized-list benchmarks before M7 performance sign-off.

## Owner validation scope (2026-10-30)

The owner selected Windows 11 x64 and the development PC as the initial performance reference (ADR 0012). Record CPU, RAM, storage, OS build and test conditions with results. Retain the existing budgets; production-schema evidence does not substitute for cold-start, whole-app memory, scrolling and concurrent-sync measurements.

## Execution evidence (2026-10-30)

Native Windows startup against 100k cached messages/25k remote attachment metadata has now been measured. Repeated fresh-process results are 3.46–3.70 seconds and approximately 169 MB working set; startup misses the two-second target. Scrolling, live concurrent sync and cached attachment-byte workloads remain unmeasured. See remaining-work execution evidence; retain existing budgets.
