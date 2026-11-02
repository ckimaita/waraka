# ADR 0026: Contacts-first editing and global attachment scope

Date: 2026-11-01. Status: DEFAULT editing/presentation choices; ATT-9 folder exclusion is owner DECIDED (#74). Scope remains lean Windows v1 under ADR 0023.

## Personal Contacts workflow

Use a mock-guided two-pane list/contact-card layout with initials, a useful email/phone subtitle, selectable identity fields and separate Edit/New states. Multiple emails/phones are separate rows with named add/remove/copy actions. Send email opens the existing compose workflow with an explicitly selected address; it never sends automatically and does not introduce an external mailto launcher. The compose view retains its existing originating-account and send validation.

Capture the edited contact identity independently of list selection. Disable browsing/import/export while editing; Cancel preserves dirty values until explicit discard, and normal main-window close prompts Keep editing/Discard for unsaved contact changes. A pending local operation is awaited without blocking the UI. Command-bar actions must honor the same busy-state guards as buttons. These are in-memory editing buffers, not contact draft autosave/crash recovery. Existing vCard UID/raw metadata remains owned by the stored contact on update.

Show the first 200 matches with explicit refine-search feedback rather than implying the full address book is displayed. Name/email/phone search and a personal-only point lookup support the card and retained saved-contact detail. Personal contacts remain distinct from historical unowned/account-owned rows. Validate address fields without accepting display-name/header injection. No schema migration or new dependency is needed; richer fields and contact-linked recent mail/files remain #41 work.

## ATT-9 Files membership

Global Attachments / Library Files predicates exclude source folder roles sent/drafts/junk/trash. Apply the predicate before count, grouping, ordering and pagination. Use canonical discovered roles, not English folder names or cached attachment.direction; an ordinary folder called Sent receipts remains eligible, and a moved eligible occurrence can retain sent direction. Preserve eligible occurrences sharing a blob with excluded mail. No mail/blob deletion occurs.

Message-scoped attachment queries retain their explicit account-owned access, including excluded source folders. Remove the global direction picker and ignore legacy global direction selection; do not silently replace the policy with direction=received. Show the scope explanation only in global browsing. Refresh active global Files after account sync completion and when entering/manual refreshing; preserve selected ID only if still in the result. Busy workspace reloads may defer until the next refresh. Role discovery must supply the canonical metadata; unknown ordinary roles are not guessed from localized names.

## Evidence / limits

Tests cover role exclusions, localized names/ordinary folders, counts/group paging, account isolation, moves/role changes, shared cached blobs and explicit message access; Contacts captured edit identity, discard and close behavior, multiple addresses, recipient membership, busy commands and limit feedback. Actual headless cards fit the supported minimum in both themes with long names. No user mailbox content was used. These checks are not a complete native screen-reader/clipboard/file-picker or later-platform certification. Preserve the finite Windows checklist and required #73 Library scope.
