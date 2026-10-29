# ADR 0005: S4 compose editor

- **Status:** Accepted
- **Date:** 2026-10-28
- **Spike:** S4

## Evidence

NuGet search found `Avalonia.Controls.RichTextEditor` 12.4.0 with a `net10.0` assembly, but package presence alone does not establish support for lists, links, inline images, web paste, RTL, serialization, accessibility, or long-term maintenance. A webview editor would couple this decision to the unresolved S1 webview decision.

## Decision

Use a plain-text compose editor with an optional HTML representation for M2. Keep the editor behind an abstraction so a rich editor can be introduced later, but rich editing is not required for v1. The owner approved this direction.

## Required follow-up

Evaluate the candidate editor and a webview-based editor against lists, links, inline images, web paste, RTL, draft round trips, accessibility, and sanitized output before considering any richer editor for a later version.
