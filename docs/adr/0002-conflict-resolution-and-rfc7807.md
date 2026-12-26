# 0002. Deterministic Conflict Resolution and RFC 7807 Error Contract

Concurrent offline edits to the same **Field Work Order** are detected optimistically by comparing the mutation's **Base Version** against the authoritative **Server Version** (and checking whether the target is a **Tombstone**), then reconciled deterministically using an explicit **Resolution Strategy** (`ServerWins`, `ClientWins`, or `MergeNotes`) rather than silent overwrites. For operator-reviewed workflows, **Conflict Tickets** store both client and server JSON snapshots and enforce single-resolution immutability, while all API domain, validation, missing-resource, and concurrency failures are emitted through a centralized exception handler as strict RFC 7807 `application/problem+json` payloads.

## Considered Options

- **Reject all version mismatches on push with `409 Conflict` and require manual client retry**: Keeps the push handler minimal, but stalls the entire **Mutation Outbox** behind a single diverged work order when technicians are in the field without dispatcher support.
- **Automatic CRDT / field-level last-write-wins using client clocks**: Eliminates explicit conflict states, but mobile device clocks drift offline and silently clobbering status or safety notes is unacceptable in field-service operations.
- **Ad-hoc JSON error objects per controller**: Faster to write initially, but forces the Flutter HTTP client to maintain fragile per-endpoint error parsers instead of one typed Problem Details decoder.

## Consequences

- **Dual conflict surfaces**: Batch push resolves conflicts inline according to the mutation's **Resolution Strategy** (falling back to the batch default) and marks the local **Field Work Order** with a `conflicted` **Local Sync Badge** plus summary, while `/api/v1/conflicts` provides an auditable **Conflict Ticket** lifecycle for explicit operator review.
- **Single-resolution invariant**: Resolving an already-resolved **Conflict Ticket** fails with `409 Conflict` (`application/problem+json`) carrying `conflictId` and `currentStatus` extensions so duplicate operator actions cannot corrupt audit history.
- **Strict error envelope across Dart and C#**: Every `400`, `404`, `409`, and `500` response includes `type`, `title`, `status`, `detail`, `instance`, and `traceId`, allowing the mobile client to distinguish retryable transport faults from terminal validation or conflict errors.
