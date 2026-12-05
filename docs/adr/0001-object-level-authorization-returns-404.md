# 0001. Another user's resource answers 404, not 403

- Status: accepted
- Requirement: SR-07

## Context

A caller can send any ID. The service must refuse to read or change a resource the caller does
not own. It can say so with 403 (forbidden) or 404 (not found).

## Decision

Return 404. Every lookup by ID filters by the owner in the same query
(`FindOwnedAsync`, `LockOwnedAsync`), so a resource that exists but belongs to someone else is
indistinguishable from one that does not exist.

## Consequences

- IDs cannot be probed to learn which resources exist (no existence oracle), and the check cannot
  be forgotten between "load" and "authorize", because there is only one step.
- 403 stays reserved for function-level denials (a missing role, SR-06), where the caller is
  allowed to know the endpoint exists.
- Support cannot tell "wrong owner" from "typo" from the status code alone; the audit log and
  request logs carry the detail.
