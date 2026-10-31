# Translation contribution and launch review

Owner-selected launch cultures: English (`en-US` source), neutral Spanish (`es`), French (`fr`) and Swahili (`sw`). Contributions and reviews use Git. Human language review is required before launch; reviewers are not assigned yet.

## Files and workflow

Use `src/App.UI/Localization/Strings.resx` as the authoritative key list. The unreviewed `Strings.es.resx`, `Strings.fr.resx` and `Strings.sw.resx` drafts now sit beside it; preserve the XML headers and stable `data name` values. Translate `value` text only. English fallback is runtime resilience, not evidence that a translation is complete. Do not fill missing translations with copied English and mark them reviewed.

Keep placeholders such as `{0}`, `{1:N0}` and `{2:N0}` intact, though their order can change to suit the language. `MessageCount` uses SmartFormat plural syntax; preserve the formatter expression and translate the alternatives. Avoid adding manual number formatting, sentence concatenation or translated resource keys. Escape XML characters such as `&` as `&amp;`.

Keep command meanings consistent across menus, buttons, accessible names and help. Preserve documented key gestures. Do not translate message content, account/provider identities, filenames or email addresses. Never paste real mailbox content or credentials into fixtures or screenshots.

Run the quality script and localization tests, then inspect runtime switching and the 1024×768 main-window layout with longer labels and Windows display scaling. Review clipping, wrapping, focus order, access through the command bar and screen-reader names. English, Arabic/Russian plural and Japanese/Arabic/pseudo-locale tests remain useful pipeline coverage; those partial fixture resources are not completed launch translations.

## Review evidence

Each translation change should name the culture and fluent reviewer, list any intentional untranslated technical terms, and record the tested screens/scaling and placeholder/plural checks. Review every source key, including error/offline/empty states, account discovery, compose, attachments and certificate-related UI as it is added. A reviewer must verify natural meaning and terminology; automated key coverage alone cannot establish that.

Do not mark S5 or launch-language sign-off complete until all source keys have reviewed translations and the runtime/layout checks pass. See ADR 0012 and the progress tracker.

## Draft resources now available

Complete neutral es/fr/sw drafts cover every current source key, including privacy/error messages, pane dividers, S/MIME states and configurable undo-send. They are available through the language picker after building. Each resource file is explicitly marked unreviewed; no fluent reviewer or launch sign-off is claimed. Review all entries, not only additions. Technical identifiers, product names and rail glyphs intentionally remain invariant.

`LaunchLocaleTests` loads each actual satellite resource set without parent fallback, checks exact key coverage and placeholder indexes, and exercises every formatter string plus counts 0/1/2/11. These tests catch missing keys and malformed formats; they do not prove translation accuracy, meaning, native layout or screen-reader quality. The owner has been asked to assign reviewers.
