# Translation contribution and launch review

Owner-selected launch cultures: English (`en-US` source), neutral Spanish (`es`), French (`fr`) and Swahili (`sw`). Contributions and reviews use Git. Human language review is required before launch; reviewers are not assigned yet.

## Files and workflow

Use `src/App.UI/Localization/Strings.resx` as the authoritative key list. Add `Strings.es.resx`, `Strings.fr.resx` or `Strings.sw.resx` beside it, preserving the XML headers and stable `data name` values. Translate `value` text only. English fallback is runtime resilience, not evidence that a translation is complete. Do not fill missing translations with copied English and mark them reviewed.

Keep placeholders such as `{0}`, `{1:N0}` and `{2:N0}` intact, though their order can change to suit the language. `MessageCount` uses SmartFormat plural syntax; preserve the formatter expression and translate the alternatives. Avoid adding manual number formatting, sentence concatenation or translated resource keys. Escape XML characters such as `&` as `&amp;`.

Keep command meanings consistent across menus, buttons, accessible names and help. Preserve documented key gestures. Do not translate message content, account/provider identities, filenames or email addresses. Never paste real mailbox content or credentials into fixtures or screenshots.

Run the quality script and localization tests, then inspect runtime switching and the 1024×768 main-window layout with longer labels and Windows display scaling. Review clipping, wrapping, focus order, access through the command bar and screen-reader names. English, Arabic/Russian plural and Japanese/Arabic/pseudo-locale tests remain useful pipeline coverage; those partial fixture resources are not completed launch translations.

## Review evidence

Each translation change should name the culture and fluent reviewer, list any intentional untranslated technical terms, and record the tested screens/scaling and placeholder/plural checks. Review every source key, including error/offline/empty states, account discovery, compose, attachments and certificate-related UI as it is added. A reviewer must verify natural meaning and terminology; automated key coverage alone cannot establish that.

Do not mark S5 or launch-language sign-off complete until all source keys have reviewed translations and the runtime/layout checks pass. See ADR 0012 and the progress tracker.
