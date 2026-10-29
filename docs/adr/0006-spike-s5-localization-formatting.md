# ADR 0006: S5 plural-capable localization formatting

- **Status:** Accepted direction; language-behavior tests still required
- **Date:** 2026-10-28
- **Spike:** S5

## Evidence

NuGet search found `SmartFormat.NET` 3.6.2. Its package contains assemblies for .NET 6, .NET 8, .NET Standard 2.0, and .NET Standard 2.1, so it is compatible with the .NET 10 target through a supported framework asset. The current spike did not yet execute plural-rule samples for English, Russian, and Arabic or decide the translator workflow.

## Decision

Use stable resource keys and keep the formatter behind a localization-service abstraction. Use SmartFormat.NET 3.6.2 as the approved formatter candidate, subject to plural samples, escaping, formatting, RTL, and translator-workflow tests. The owner approved this direction.

## Required follow-up

Add automated samples for en, ru, and ar; verify no sentence concatenation is required; test runtime language switching and pseudo-locale expansion; document the resx/Weblate or gettext workflow before accepting T-31.

## Implementation follow-up (2026-10-29)

SmartFormat is now behind the resource service; en/ru/ar plural tests and actual headless runtime Japanese/Arabic/pseudo-locale tests pass. Satellite language discovery and language preference persistence are implemented. The partial resources are pipeline fixtures; complete translations and translator-workflow review remain acceptance work (ADR 0009).
