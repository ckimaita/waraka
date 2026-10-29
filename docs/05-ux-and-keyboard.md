# 05. UX, keyboard and i18n

Mocks: https://claude.ai/artifact/CUZtCWHru8NnksHseFKEQ9 (light theme, 1280x800 desktop). They show intent and hierarchy; they are not pixel specs.

## 1. Design tokens (from the mocks)
| Token | Value | Use |
|---|---|---|
| `bg.app` | `#F5F6F8` | app background, input fill |
| `bg.surface` | `#FFFFFF` | panes |
| `bg.rail` | `#17202B` | left app rail |
| `accent` | `#1D5FD1` | primary buttons, active rail item |
| `accent.soft` | `#E6EEFB` / `#DCE7FA` | selected row / chips / avatar fill |
| `accent.text` | `#17479E` | text on soft accent |
| `text` / `text.muted` | `#1B2430` / `#5B6674` | body / secondary |
| `border` | `#DDE2E8` (rows `#EEF1F4`) | dividers |
| `warn.bg` / `warn.text` | `#FCE3CF` / `#7A3A0A` | conflicts, second calendar color |
Type: system UI font (mocks used IBM Plex Sans as a stand-in); 14 px body, 18-24 px headings. Radius 6-8 px. Avatar circles 36 px with initials. All colors via tokens so a dark theme can be added later (DEFERRED).

## 2. Global layout
Left **app rail** (64 px, dark): Mail, Calendar, Contacts, Attachments, spacer, Settings. Content to the right, per screen below. Status and sync indicator in the window footer. Rail items have tooltips and keyboard access.

## 3. Screens (mock names in quotes)
1. **"Mail"**: three panes: folders + "New message" + labels (220 px); message index with search, unread-first toggle, avatar, sender, time, subject, snippet (360 px); reading pane with toolbar (Reply, Reply all, Forward | Archive, Delete), subject, header, body, attachment card, quick-reply field.
2. **"Compose"**: separate window: From, To/Cc/Bcc chips, Subject, formatting toolbar (Link, Attach file, Insert event; bold/italic if rich text is chosen, see MAIL-8), body, attachment chips, footer with Send, Save draft, Discard, draft-saved time.
3. **"Meeting invite"**: reading pane shows invite card: title, When/Where/Who, conflict banner, **Accept / Tentative / Decline / Propose new time**; right panel "Your <day>" mini timeline showing the invite as a dashed block against existing events, attendee availability (Free/Busy/Unknown) and "everyone free" suggestion when data exists.
4. **"Calendar"**: mini month + calendars list + "New event"; Day/Week/Month tabs; week grid with colored event blocks.
5. **"Contacts"**: list with initials avatars, group letters and a subtitle line that names channels (for example "Product · WhatsApp, Telegram"); detail with name, title, Edit, **Send email / Schedule meeting**, basic fields, **Social** (Instagram, Facebook, TikTok, X, LinkedIn, Add handle), **Messaging** (SMS, WhatsApp, Telegram, Signal rows with status text and action), then **Recent messages** and **Attachments** side by side ("View all N").
6. **"Attachments: list"**: left filters (All files with count, Received, Sent, **File type** checkboxes, Filter by Sender/Date/Size); toolbar with search, **Group**, sort, List/Grid toggle; rows lead with type badge, bold filename, size and type, then sender, subject, date; **Open email** button per row; preview pane (preview, Open, Save as, "Received in" with Go to email).
7. **"Attachments: grid"**: 4-column cards with preview tile, filename, size, subject, sender and date.
8. **"Attachments: by sender"**: sender group headers (avatar, name, file count) with file rows beneath.

Messaging-channel rows in Contacts are **stored and displayed only** in v1 (detection and chat are DEFERRED); show status text such as "Not detected"/"Confirmed by you" without implying live lookup.

## 4. States every screen needs
Empty, loading (skeleton, no spinners that block), offline, sync error with action, partial data (body or attachment not downloaded), permission/auth needed, and very long content (truncation with tooltip). Add these to the Headless tests.

## 5. Keyboard model
Alpine-inspired: **single-key, context-sensitive**, discoverable with `?`. Keymaps are JSON data per context (KEY-3). Text inputs keep OS shortcuts (KEY-4). The baseline below borrows Alpine conventions and adds keys for calendar, contacts and attachments; **owner to review the proposals marked P**.

### Main menu context (rail-level)
| Key | Command |
|---|---|
| `I` | Message index (inbox) |
| `L` | Folder list |
| `C` | Compose |
| `A` | Contacts (address book) |
| `K` P | Calendar |
| `F` P | Attachments (Files) |
| `S` | Settings |
| `?` | Help / key list |
| `Q` | Quit (confirm) |
| `Ctrl+K` P | Command bar |

### Message index
| Key | Command | Key | Command |
|---|---|---|---|
| `N` / `Down` | Next message | `P` / `Up` | Previous message |
| `Enter` / `V` | Open message | `D` | Delete (mark/move to Trash) |
| `U` | Undelete | `R` | Reply (`Shift+R` reply all) |
| `F` | Forward | `S` | Save / move to folder |
| `E` | Export message | `W` | Where is (search) |
| `J` | Jump to message/folder | `;` | Select by criteria |
| `:` | Select current | `A` | Apply command to selection |
| `Tab` | Next unread | `X` | Expunge / empty deleted |
| `-` / `Space` | Page up / down | `<` | Back |

### Reader and compose
Reader: `N`/`P` next/prev message, `Space` page down, `-` page up, `R`, `F`, `D`, `<` back to index, `T` take address into contacts, `H` P toggle HTML/plain text. Compose: `Ctrl+X` send, `Ctrl+C` cancel/discard (confirm), `Ctrl+O` P postpone/save draft, `Ctrl+T` P address picker, `Tab` field next.

### Calendar P
`D`/`W`/`M` day/week/month, `T` today, `N`/`P` next/previous period, arrow keys move between events, `Enter` open event, `C` new event, `Esc` back. Invite card: `A` Accept, `T` Tentative, `D` Decline (confirm).

### Contacts P
`N`/`P` next/prev, `Enter` open, `C` new contact, `E` edit, `M` compose to contact, `W` search, `F` attachments for this contact.

### Attachments P
`N`/`P` move, `Enter` open file, `O` open email, `S` save as, `V` list/grid/by-sender cycle, `W` search, `T` toggle type filters panel, `Tab` next group.

Rules: every command has a stable id; no key may be bound twice in one context (report conflicts); the help overlay is generated from the active keymap; all commands appear in the command bar.

## 6. Internationalization
- `.resx` source `en-US`; keys are stable, descriptive (`mail.reply.button`), never English text.
- Runtime language switch re-renders without restart; fallback chain: selected culture, neutral culture, en-US.
- Plurals through a plural-capable formatter (ADR in M0); never concatenate sentences.
- Dates/times formatted from NodaTime with culture patterns; first day of week and 12/24h follow the OS unless overridden.
- RTL: `FlowDirection` mirrored; icons with direction are mirrored; test with Arabic or Hebrew.
- Pseudo-locale (expanded, accented) in CI to catch truncation and hard-coded strings.
- Layouts allow 40 percent text expansion; no fixed-width labels.

## 7. Accessibility
Automation names and roles on every control; logical focus order; visible focus ring; contrast AA; status never conveyed by color alone (mocks use text for Free/Busy and channel status); respects OS text scaling and reduced motion.
