# ADR 0022 - Secret protection port

- Status: Accepted
- Date: 2026-10-20

## Context
Provider credentials are stored as `EncryptedSecret`, while encryption belongs to infrastructure.

## Decision
Expose `ISecretProtector` with `Protect` and `Unprotect` operations in Domain.

## Options considered
- Encrypt inside `AiProviderConfig`: rejected because key management and cryptography are infrastructure concerns.
- Store plaintext: rejected because persisted provider credentials must remain protected.

## Consequences
The host supplies an implementation; no encryption package or implementation is introduced here.
