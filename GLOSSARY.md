# FieldSync

Offline-first field-service synchronization context governing how mobile devices author work order changes without network connectivity and converge deterministically with the central server.

## Language

### Work Orders & Field Evidence

**Field Work Order**:
A field-service assignment for a customer site that tracks operational status, priority, technician notes, an inspection checklist, optional GPS coordinates, and an authoritative **Server Version**.
_Avoid_: Ticket, job, task, order item

**Order Attachment**:
A piece of field evidence (such as a photo or document) captured on a **Device** for a **Field Work Order** and verified by an integrity checksum and client-assigned **Idempotency Key**.
_Avoid_: File upload, media blob, asset

**Device**:
A technician's mobile client that holds a local replica of **Field Work Orders**, queues offline changes in a **Mutation Outbox**, and reports fleet health through periodic heartbeats.
_Avoid_: Handset, terminal, client app

### Offline Synchronization Protocol

**Mutation Outbox**:
A durable, ordered queue on a **Device** that holds uncommitted offline changes to **Field Work Orders** until the server acknowledges them.
_Avoid_: Pending queue, sync buffer, local log

**Idempotency Key**:
A client-generated unique identifier assigned to a single offline mutation or **Order Attachment** so retried deliveries are recognized as duplicates rather than re-applied.
_Avoid_: Request ID, correlation ID, deduplication token

**Base Version**:
The **Server Version** of a **Field Work Order** observed by a **Device** when an offline mutation was authored, used to detect concurrent modifications.
_Avoid_: Expected version, local revision, client version

**Server Version**:
A monotonically increasing integer maintained by the server for each **Field Work Order** that increments on every accepted update, soft deletion, or conflict merge.
_Avoid_: Row version, revision number, ETag

**Mutation Outcome**:
The server's disposition for a single pushed mutation: applied cleanly, ignored as a duplicate of a prior **Idempotency Key**, or reconciled through a **Resolution Strategy**.
_Avoid_: Sync status, push result, ack code

**Sync Cursor**:
A server-issued UTC watermark marking the point up to which a **Device** has pulled incremental **Field Work Order** changes and **Tombstones**.
_Avoid_: Checkpoint, offset, watermark token, last-synced timestamp

**Tombstone**:
A soft-deleted **Field Work Order** retained with a deletion timestamp so offline **Devices** learn of the removal during incremental delta pulls and converge on the deletion.
_Avoid_: Soft delete flag, ghost record, deletion marker

**Sync Audit Entry**:
An immutable server record of a processed offline mutation capturing the originating **Device**, **Idempotency Key**, **Mutation Outcome**, resulting **Server Version**, and any applied **Resolution Strategy**.
_Avoid_: Sync log, change history, event record

### Conflict Detection & Resolution

**Sync Conflict**:
A version divergence detected when an incoming offline mutation carries a **Base Version** that does not match the current **Server Version** of the target **Field Work Order**, or targets a **Tombstone**.
_Avoid_: Merge error, race condition, stale write

**Conflict Ticket**:
A persisted audit record of a **Sync Conflict** capturing both the client payload and the authoritative server snapshot until an operator resolves it once and only once.
_Avoid_: Conflict alert, discrepancy, collision record

**Resolution Strategy**:
The deterministic policy used to reconcile a **Sync Conflict**: preserve the server state (server wins), overwrite with the client mutation (client wins), or combine offline notes and missing metadata into the server state (merge notes).
_Avoid_: Merge policy, conflict mode, tie-breaker

**Local Sync Badge**:
The synchronization state shown on a **Device** for a **Field Work Order**: synced with the server, pending delivery from the **Mutation Outbox**, or reconciled after a **Sync Conflict**.
_Avoid_: Sync indicator, dirty flag, status pill
