# 0001. Idempotent Batch Push and Tombstone Delta Pull

Field technicians operate with intermittent connectivity where requests routinely time out after the server has already committed them, so we execute **Mutation Outbox** pushes inside a single ACID transaction keyed by client-generated **Idempotency Keys** (`ClientMutationId`) and stream incremental updates via a UTC **Sync Cursor** that includes soft-deleted **Tombstones** (`DeletedAtUtc != null`). On every retry with the same **Idempotency Key**, the server consults the unique **Sync Audit Entry** index and returns `DuplicateIgnored` with the authoritative **Field Work Order** state rather than re-applying the write or drifting the **Server Version**.

## Considered Options

- **Stateless last-write-wins without an idempotency audit table**: Simpler schema, but retried network timeouts cause duplicate creates, lost updates, and non-monotonic version drift across **Devices**.
- **Hard deletes with periodic full-table resyncs**: Avoids storing **Tombstones**, but forces mobile clients to re-download the entire work-order catalog to discover deletions, wasting bandwidth on cellular links.
- **Database-specific CDC or rowversion log**: Provides strict total ordering on SQL Server, but breaks parity with SQLite integration tests and complicates cross-engine portability between SQL Server and Drift SQLite.

## Consequences

- **Atomic local writes on mobile**: Every offline create, update, or soft delete on a **Device** must commit the local **Field Work Order** change and its **Mutation Outbox** entry in the same SQLite transaction, preserving the same **Idempotency Key** across exponential-backoff retries.
- **Inclusive pull watermark**: Incremental pulls query `UpdatedAtUtc >= sinceUtc` ordered by `(UpdatedAtUtc, Id)` and advance the **Sync Cursor** to the server's `ServerTimestampUtc`; clients must apply pulled records idempotently so boundary rows returned twice remain harmless.
- **Tombstone retention**: **Tombstones** must remain queryable for at least as long as a **Device** can stay offline before requiring a full re-bootstrap; compacting old **Tombstones** later requires an explicit reset signal to stale clients.
