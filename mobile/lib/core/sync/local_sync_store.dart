import 'sync_models.dart';

abstract interface class LocalSyncStore {
  Stream<List<WorkOrderRecord>> watchActiveOrders();
  Future<List<WorkOrderRecord>> listActiveOrders();
  Future<WorkOrderRecord?> getOrderById(String id);

  Future<String> upsertOrderAndEnqueueMutation({
    required WorkOrderRecord order,
    required SyncOperationType operation,
    required int baseVersion,
    required String clientMutationId,
    required ConflictResolutionStrategy conflictStrategy,
    required DateTime nowUtc,
  });

  Future<String> softDeleteOrderAndEnqueueMutation({
    required String orderId,
    required int baseVersion,
    required String clientMutationId,
    required ConflictResolutionStrategy conflictStrategy,
    required DateTime nowUtc,
  });

  Stream<List<OutboxMutationRecord>> watchOutboxEntries();
  Future<List<OutboxMutationRecord>> getDueOutboxEntries(
    DateTime nowUtc, {
    bool includeAllFailed = false,
  });

  Future<void> markOutboxSyncing(List<String> clientMutationIds, DateTime nowUtc);
  Future<void> removeOutboxEntry(String clientMutationId);
  Future<void> markOutboxFailed({
    required String clientMutationId,
    required int nextRetryCount,
    required DateTime nextRetryAtUtc,
    required String errorMessage,
    required DateTime nowUtc,
  });
  Future<void> markOutboxConflicted({
    required String clientMutationId,
    required String summary,
    required DateTime nowUtc,
  });
  Future<void> resetFailedOutboxEntries(DateTime nowUtc);

  Future<void> applyAuthoritativeServerOrder(
    WorkOrderRecord serverOrder, {
    LocalSyncBadge badge = LocalSyncBadge.synced,
    String? conflictSummary,
  });

  Future<DateTime?> getLastPullCursorUtc();
  Future<void> setLastPullCursorUtc(DateTime cursorUtc);
}
