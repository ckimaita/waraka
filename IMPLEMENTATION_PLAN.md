# Implementation Plan

This file is the single source of truth for the current implementation state.

## Completed

- [x] Define the `IMailProvider` contract in `App.Core`.
- [x] Implement the IMAP provider in `App.Mail.Imap.MailKitImapProvider`.
- [x] Implement `ReadMailService` against `IMailProvider`.
- [x] Register `IAppClock` in the desktop composition root.
- [x] Add and register `UnavailableMailProvider` so the desktop can launch before an account is configured.
- [x] Register `IReadMailService` in the desktop composition root.

## Current root cause and resolution

- [x] Diagnose the launch exception: `ReadMailService` could not be activated because `IMailProvider` was absent from dependency injection.
- [x] Prevent the follow-up activation failure by registering `IAppClock` as well; it is also a constructor dependency of `ReadMailService` and `ReadMailViewModel`.
- [x] Use a startup-safe unavailable/mock provider rather than constructing `MailKitImapProvider` without account settings or credentials.

## Security decisions

- [x] Persist account metadata in SQLite, but keep provider secrets out of the database.
- [x] Use an encrypted local file for durable secrets.
- [ ] Select and implement the platform-appropriate key protection mechanism; the encryption key must not be stored unprotected beside the secret file.

## Remaining work

- [ ] Add account configuration and persistence.
- [ ] Resolve the active account and register an account-scoped `MailKitImapProvider` in place of `UnavailableMailProvider`.
- [ ] Implement the encrypted local-file secret store and its key-protection mechanism.
- [ ] Supply a secure access-token factory to `MailKitImapProvider`.
- [ ] Add focused tests for the unavailable provider and desktop service validation.
- [ ] Add UI flow for configuring an account and reporting the unavailable-provider state.

## Acceptance criteria

- The desktop process starts without an account configured.
- Dependency injection can resolve `ShellViewModel`, `ReadMailViewModel`, and `IReadMailService`.
- No IMAP connection is attempted until an account is configured.
- Once account configuration exists, the unavailable registration is replaced by the active account provider.