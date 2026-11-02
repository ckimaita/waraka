# ADR 0027: Automatic useful-contact capture

Date: 2026-11-01. Status: owner DECIDED incoming and outgoing scope; DEFAULT implementation boundaries. Covers CON-6 / #75. Signature suggestions remain separate #76.

## Capture and ownership

Capture outgoing To/Cc only after acknowledged submission and persisted sent status. Bcc, drafts, rejected/uncertain sends do not qualify. Capture incoming From only with a single mailbox and known classification evidence. Request List-Id, List-Unsubscribe, Precedence and Auto-Submitted with IMAP header summaries, without fetching bodies. List headers, bulk/list/junk precedence and Auto-Submitted other than no exclude incoming messages. Missing/uncollected evidence defers capture; bounded invalid evidence remains unknown and can be retried when known metadata arrives. Post-parse limits are not a hard isolation guarantee against hostile transport literals.

Schema version 7 adds normalized email keys, origin/review flags, classification facts, acknowledged-submission time, settings, durable capture jobs, source ownership and deletion/address suppressions. Normalize casing only; preserve plus tags and provider aliases. Match addresses, never display names. Preserve legacy origins as unknown, existing manual/imported/synced fields, and ambiguous duplicate contacts. Exported vCards do not confer trusted provenance when imported; imports are reviewed/imported. Origins never grant remote-content, link or S/MIME trust.

New capture starts at the later of account creation and global enable time. Initial settings initialization establishes the enable cutoff. There is no historical rebuild. Disabling then enabling establishes a new cutoff. A bounded worker consumes 25 jobs per account pass; outgoing parsing reads at most 64 KiB of headers and 256 To/Cc mailboxes. Mail submission state is independent of capture parsing. Jobs contain source IDs rather than copied message content. Duplicate processing is idempotent and uses the serialized SQLite writer.

Skip own identities, malformed addresses and exact generic localparts, case-insensitively and before a plus tag. Defaults exclude noreply/no-reply/donotreply/do-not-reply, mailer-daemon/postmaster, bounce/bounces, newsletter/newsletters and unsubscribe. Do not blanket-exclude support/info/hello/sales. Contacts exposes Pause/Enable and explicit editable ignore rules; origins and reviewed automatic contacts remain visible/filterable. Removing contacts or addresses persists suppression; explicit manual re-add clears it. Editing an automatic contact marks it reviewed without rewriting origin.

Removing an account removes its source ledger. Unreviewed automatic-only personal contacts sourced solely from that account are removed; reviewed/adopted, manual/imported/synced, unknown and other-account-sourced contacts remain. Account-owned contact details from unrelated accounts are never matched/adopted. No contact is automatically uploaded or synchronized.

## Evidence and remaining acceptance

Controlled tests cover selected-header IMAP responses (known absent, bulk, uncollected), acknowledged vs uncertain sends, Bcc exclusion, useful/generic/own identities, retry/idempotence, correction and persistent suppression, pause/cutoffs, account removal, forged import provenance and populated v6 migration. Headless coverage checks provenance and capture controls alongside existing editor safety. No new dependency was added; pinned MimeKit/MailKit APIs were checked against installed package documentation. Native keyboard/accessibility review remains part of the finite Windows release checklist; these tests do not certify later operating systems.
