# ADR 0016: Mock-guided desktop redesign and appearance

- Date: 2026-10-30
- Status: Owner-decided visual direction; implementation defaults below
- Supersedes: dark-theme deferral and the previous side-rail presentation direction

Use the owner's `mocks/New-UI.html` as a visual/structural guide across implemented screens, preserving features absent from it. Keep Avalonia Fluent and native desktop window chrome; no HTML app shell, remote fonts/scripts, mobile simulator or additional UI dependency. Calendar and Contacts remain unavailable until implemented.

The shared design uses a top navigation bar, indigo accents, distinct surfaces, rounded cards/controls and clearer primary/secondary hierarchy. Preserve command registry/keymap behavior, account and mirror controls, privacy/S/MIME notices, recovery, attachments views and both mail dividers. Secondary reader actions remain accessible through an expandable group and named commands.

Use semantic Light/Dark resource dictionaries plus Fluent palettes. Store `ui.theme` as system/light/dark in the existing settings table (no migration). Unknown/missing values follow the system. Apply the saved preference before constructing the main window. All application windows inherit the requested appearance. Theme changes do not recreate views or reset selection, compose data or splitter widths. Retain authored HTML mail colors; app chrome and plain text follow the appearance.

Expose System/Light/Dark through the shell Appearance menu and settings picker. Commands: theme.system, theme.light, theme.dark, theme.cycle and settings.theme. All new labels use resources, including unreviewed es/fr/sw translations.

Validation covers preference reopening/rejection of invalid choices, live resource changes, command/navigation continuity, minimum-size top navigation, existing divider behavior and satellite resource parity. Windows native synthetic-data visual checks cover the implementation; broader screen-reader/high-contrast/scaling and other-platform native release acceptance remain separate gates.

Attachment handoff, database tuning, scanner integration and decoder isolation are deliberately queued in [the backlog](../backlog.md) at the owner's request; this presentation change does not implement them.
