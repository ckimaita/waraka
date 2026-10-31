# AGENTS.md: read this first

Project: Waraka (formerly Mailtree), by Byte 10 / Byte10.com. Bundle identifier: `com.byte10.waraka` (ADR 0008). A cross-platform **desktop** email client with calendar, contacts and a first-class attachments view. C# / .NET / Avalonia. Keyboard-first, in the spirit of Alpine.

Spec written: 2026-10-28. Owner/organization: Byte 10. Visual mocks: mocks/ folder (8 screens, see `docs/05-ux-and-keyboard.md`). Canonical requirements, backlog and status: `docs/01-product-spec.md` (sections 4–8). Derived overview: `docs/implementation-and-progress-tracker.md`.

## Reading order

1. `docs/01-product-spec.md`: what to build, requirement IDs, acceptance criteria
2. `docs/03-tech-decisions.md`: every technical decision with a status
3. `docs/02-architecture.md`: solution layout, boundaries, sync design
4. `docs/04-data-model.md`: SQLite schema sketch
5. `docs/05-ux-and-keyboard.md`: screens, keymap, i18n, accessibility
6. `docs/06-roadmap-and-open-questions.md`: milestones, spikes, risks, open questions
7. `mocks/`: screen mocks

## Decision status legend (used everywhere)

* **DECIDED**: the owner chose this. Do not change it. If it blocks you, stop and ask.
* **DEFAULT**: a recommendation the owner accepted unless they object. Change it only by writing an ADR (`docs/adr/NNNN-title.md`) and flagging it in your PR.
* **OPEN**: not decided. Run the named spike, write an ADR with evidence, then proceed. Do not silently pick.
* **DEFERRED**: out of scope for v1. Do not build it. Leave extension points only if cheap.

## Working agreements

* **Never invent a library API.** Read the package's docs or source, check the current stable version on NuGet, and pin versions in `Directory.Packages.props` (central package management). Record each dependency's license in `docs/licenses.md`; the project license is proprietary (ADR 0008), and dependency distribution obligations still matter.
* Mocks show intent, not pixels. Match structure, hierarchy and behavior; use the Avalonia Fluent theme and the tokens in `docs/05-ux-and-keyboard.md`.
* Strings in mocks like `\\\[ACCOUNT NAME]` or `\\\[PHONE NUMBER]` are placeholders. Never ship bracket text; use localization keys.
* All user-visible text goes through the localization layer from the first commit. No hard-coded strings in XAML or code.
* All times go through NodaTime. No `DateTime` in domain or storage code.
* Every user action is a named command in the command registry so the keymap can bind it (see KEY requirements).
* The UI never blocks: async all the way, no sync-over-async, no network or disk I/O on the UI thread.
* Small, reviewable PRs. Each PR has tests, updated docs if a decision or schema changed, and no TODOs without an issue.

## Security and privacy non-negotiables

* No telemetry. Network calls are limited to the user's own mail, calendar and contact servers, OAuth endpoints, and account-setup discovery authorized by ACC-6 / ADR 0010 (provider autoconfig, DNS, and domain-only Thunderbird ISPDB lookups). Discovery never sends credentials or tokens; ISPDB never receives the full email address. Manual setup can bypass discovery.
* Credentials and tokens live only in the OS secret store, never in SQLite, config files or logs.
* Logs never contain message bodies, subjects, addresses, tokens or attachment names. Redact at the logging layer.
* Remote content in HTML mail is blocked by default. Scripts never run in the mail view.
* Attachments are never executed automatically (see ATT requirements).

## Definition of done (any feature)

The requirement IDs it covers are met. Unit tests exist, plus Avalonia.Headless tests where UI is involved. It works on Windows, macOS and Linux (CI matrix). A keyboard path exists and is documented. Strings are localized and accessibility names set. No secrets or PII in logs. Docs updated.

## When unsure

Ask the owner a specific question with options and a recommendation. Prefer a spike with a written result over a guess.

