# ADR 0024: Local Calendar and Contacts foundations

Date: 2026-11-01. Status: DEFAULT implementation choices within owner-decided ADR 0023 scope.

Use existing calendars/events and contacts/child tables through Core `ILocalCalendarStore` / `ILocalContactStore`. Personal workspaces are device-local and independent of mail-account deletion. Calendar reads/mutations require is_local=1 and account_id IS NULL; event updates additionally constrain calendar and UID. Schema 6 adds contacts.is_local, default 0, so historical unowned contacts are not silently adopted. Local contacts require is_local=1 and NULL account ownership; compose suggestions include these intentional personal contacts plus the active account's existing scoped sources.

SQLite writes and child replacement are transactional through the existing writer queue. Local editors issue storage and recurrence work off the UI thread, with input/result bounds. No new dependencies, credentials, telemetry or network calls. Local-only status is visible. Forward migration retains historical contacts and mail; ordinary backup/recovery rules apply.

The first Calendar UI is a bounded day/week/month-range agenda and whole-series appointment editor, with explicit IANA zone and ISO date/time input. It reuses the existing iCal.NET codec and NodaTime conversion boundary. Strict local-time creation rejects gaps/ambiguities; all-day end dates are exclusive. Deleting a series or contact requires explicit inline confirmation. The first editor refuses imported exception sets rather than discarding overrides. Grid views, exception editing, notifications and import/export remain tracked #32/#34/#41 work; no complete Calendar/Contacts claim is made.

A stored calendar document remains the authoritative iCalendar resource, not a lossy projection. `ReadDraft` exposes supported master fields only; import/editor preservation requires further coverage before enabling arbitrary imported edits. Calendar expansion has existing bounded codec checks plus visible-query aggregate/result limits. Do not broaden recurrence support or parsing limits silently. Library booking-to-event can reuse these abstractions after that feature is implemented.

All controls use localization keys and accessible input names; new launch-language text currently needs the existing human translation pass. Named commands and command-palette access exist; Ctrl+Alt+C/ Ctrl+Alt+A open Calendar/Contacts, while ordinary text editing remains untouched.
