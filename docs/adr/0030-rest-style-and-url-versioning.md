# ADR 0030 - REST style and URL versioning

- Status: Accepted
- Date: 2026-10-22

## Context
The Web client and any future client need a stable HTTP contract. The domain is command oriented (invalid transitions, typed escalation), so a pure CRUD style would hide the rules. Decision R1 of task 2.5.

## Decision
JSON over HTTPS under base path `/api/v1` (`/health` stays outside). Plural kebab-case resource nouns, camelCase properties, uuid string ids, RFC 3339 UTC timestamps, enums as C# member names, PascalCase VerbNoun operationIds. State changes are modelled as named sub-resources of the domain command, not RPC verbs. A breaking change creates `/api/v2` alongside `/api/v1`.

## Options considered
- Header or media-type versioning: rejected because it is invisible in logs and links and harder to test by hand for a small team.
- GraphQL: rejected because the operations are few, command shaped and need status-code semantics (409, 412, 202) that REST gives directly.
- Numeric enums: rejected because strings are self-describing and match the C# names the domain already uses.

## Consequences
Every module follows the same naming rules, linted by Redocly. Clients are pinned to a version in the URL. Two versions may run at once during a migration.
