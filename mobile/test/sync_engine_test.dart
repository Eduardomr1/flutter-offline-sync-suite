import 'dart:async';
import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';

import 'package:field_sync_mobile/core/config/sync_config.dart';
import 'package:field_sync_mobile/core/network/sync_api_client.dart';
import 'package:field_sync_mobile/core/sync/local_sync_store.dart';
import 'package:field_sync_mobile/core/sync/sync_engine.dart';
import 'package:field_sync_mobile/core/sync/sync_models.dart';

class _InMemoryLocalSyncStore implements LocalSyncStore {
  final Map<String, WorkOrderRecord> _orders = {};
  final List<OutboxMutationRecord> _outbox = [];
  int _nextOutboxId = 1;
  DateTime? _lastPullCursor;

  final _ordersController =
      StreamController<List<WorkOrderRecord>>.broadcast();
  final _outboxController =
      StreamController<List<OutboxMutationRecord>>.broadcast();

  List<OutboxMutationRecord> get currentOutbox => List.unmodifiable(_outbox);
  WorkOrderRecord? rawOrder(String id) => _orders[id];

  @override
  Stream<List<WorkOrderRecord>> watchActiveOrders() => _ordersController.stream;

  @override
  Future<List<WorkOrderRecord>> listActiveOrders() async {
    return _orders.values.where((o) => !o.isDeleted).toList();
  }

  @override
  Future<WorkOrderRecord?> getOrderById(String id) async => _orders[id];

  @override
  Future<String> upsertOrderAndEnqueueMutation({
    required WorkOrderRecord order,
    required SyncOperationType operation,
    required int baseVersion,
    required String clientMutationId,
    required ConflictResolutionStrategy conflictStrategy,
    required DateTime nowUtc,
  }) async {
    _orders[order.id] = order;
    _outbox.add(
      OutboxMutationRecord(
        id: _nextOutboxId++,
        clientMutationId: clientMutationId,
        entityId: order.id,
        operation: operation,
        baseVersion: baseVersion,
        payloadJson: jsonEncode({
          'orderCode': order.orderCode,
          'customerName': order.customerName,
          'siteAddress': order.siteAddress,
          'technicianName': order.technicianName,
          'status': order.status.apiValue,
          'priority': order.priority.apiValue,
          'notes': order.notes,
          'checklistJson': order.checklistJson,
          'latitude': order.latitude,
          'longitude': order.longitude,
        }),
        conflictStrategy: conflictStrategy,
        status: OutboxEntryStatus.pending,
        retryCount: 0,
        createdAtUtc: nowUtc,
        updatedAtUtc: nowUtc,
      ),
    );
    _emit();
    return clientMutationId;
  }

  @override
  Future<String> softDeleteOrderAndEnqueueMutation({
    required String orderId,
    required int baseVersion,
    required String clientMutationId,
    required ConflictResolutionStrategy conflictStrategy,
    required DateTime nowUtc,
  }) async {
    final existing = _orders[orderId];
    if (existing != null) {
      _orders[orderId] = existing.copyWith(
        deletedAtUtc: nowUtc,
        updatedAtUtc: nowUtc,
        syncBadge: LocalSyncBadge.pending,
      );
    }
    _outbox.add(
      OutboxMutationRecord(
        id: _nextOutboxId++,
        clientMutationId: clientMutationId,
        entityId: orderId,
        operation: SyncOperationType.delete,
        baseVersion: baseVersion,
        payloadJson: '{}',
        conflictStrategy: conflictStrategy,
        status: OutboxEntryStatus.pending,
        retryCount: 0,
        createdAtUtc: nowUtc,
        updatedAtUtc: nowUtc,
      ),
    );
    _emit();
    return clientMutationId;
  }

  @override
  Stream<List<OutboxMutationRecord>> watchOutboxEntries() =>
      _outboxController.stream;

  @override
  Future<List<OutboxMutationRecord>> getDueOutboxEntries(
    DateTime nowUtc, {
    bool includeAllFailed = false,
  }) async {
    return _outbox.where((entry) {
      final eligible = entry.status == OutboxEntryStatus.pending ||
          entry.status == OutboxEntryStatus.failed;
      if (!eligible) return false;
      if (includeAllFailed) return true;
      return entry.nextRetryAtUtc == null ||
          !entry.nextRetryAtUtc!.isAfter(nowUtc);
    }).toList();
  }

  @override
  Future<void> markOutboxSyncing(
    List<String> clientMutationIds,
    DateTime nowUtc,
  ) async {
    for (var i = 0; i < _outbox.length; i++) {
      final item = _outbox[i];
      if (clientMutationIds.contains(item.clientMutationId)) {
        _outbox[i] = OutboxMutationRecord(
          id: item.id,
          clientMutationId: item.clientMutationId,
          entityId: item.entityId,
          operation: item.operation,
          baseVersion: item.baseVersion,
          payloadJson: item.payloadJson,
          conflictStrategy: item.conflictStrategy,
          status: OutboxEntryStatus.syncing,
          retryCount: item.retryCount,
          lastError: item.lastError,
          nextRetryAtUtc: item.nextRetryAtUtc,
          createdAtUtc: item.createdAtUtc,
          updatedAtUtc: nowUtc,
        );
      }
    }
    _emit();
  }

  @override
  Future<void> removeOutboxEntry(String clientMutationId) async {
    _outbox.removeWhere((e) => e.clientMutationId == clientMutationId);
    _emit();
  }

  @override
  Future<void> markOutboxFailed({
    required String clientMutationId,
    required int nextRetryCount,
    required DateTime nextRetryAtUtc,
    required String errorMessage,
    required DateTime nowUtc,
  }) async {
    for (var i = 0; i < _outbox.length; i++) {
      final item = _outbox[i];
      if (item.clientMutationId == clientMutationId) {
        _outbox[i] = OutboxMutationRecord(
          id: item.id,
          clientMutationId: item.clientMutationId,
          entityId: item.entityId,
          operation: item.operation,
          baseVersion: item.baseVersion,
          payloadJson: item.payloadJson,
          conflictStrategy: item.conflictStrategy,
          status: OutboxEntryStatus.failed,
          retryCount: nextRetryCount,
          lastError: errorMessage,
          nextRetryAtUtc: nextRetryAtUtc,
          createdAtUtc: item.createdAtUtc,
          updatedAtUtc: nowUtc,
        );
      }
    }
    _emit();
  }

  @override
  Future<void> markOutboxConflicted({
    required String clientMutationId,
    required String summary,
    required DateTime nowUtc,
  }) async {
    for (var i = 0; i < _outbox.length; i++) {
      final item = _outbox[i];
      if (item.clientMutationId == clientMutationId) {
        _outbox[i] = OutboxMutationRecord(
          id: item.id,
          clientMutationId: item.clientMutationId,
          entityId: item.entityId,
          operation: item.operation,
          baseVersion: item.baseVersion,
          payloadJson: item.payloadJson,
          conflictStrategy: item.conflictStrategy,
          status: OutboxEntryStatus.conflicted,
          retryCount: item.retryCount,
          lastError: summary,
          nextRetryAtUtc: item.nextRetryAtUtc,
          createdAtUtc: item.createdAtUtc,
          updatedAtUtc: nowUtc,
        );
      }
    }
    _emit();
  }

  @override
  Future<void> resetFailedOutboxEntries(DateTime nowUtc) async {
    for (var i = 0; i < _outbox.length; i++) {
      final item = _outbox[i];
      if (item.status == OutboxEntryStatus.failed ||
          item.status == OutboxEntryStatus.syncing) {
        _outbox[i] = OutboxMutationRecord(
          id: item.id,
          clientMutationId: item.clientMutationId,
          entityId: item.entityId,
          operation: item.operation,
          baseVersion: item.baseVersion,
          payloadJson: item.payloadJson,
          conflictStrategy: item.conflictStrategy,
          status: OutboxEntryStatus.pending,
          retryCount: item.retryCount,
          lastError: item.lastError,
          nextRetryAtUtc: null,
          createdAtUtc: item.createdAtUtc,
          updatedAtUtc: nowUtc,
        );
      }
    }
    _emit();
  }

  @override
  Future<void> applyAuthoritativeServerOrder(
    WorkOrderRecord serverOrder, {
    LocalSyncBadge badge = LocalSyncBadge.synced,
    String? conflictSummary,
  }) async {
    _orders[serverOrder.id] = serverOrder.copyWith(
      syncBadge: badge,
      lastConflictSummary: conflictSummary,
      clearConflictSummary: conflictSummary == null,
    );
    _emit();
  }

  @override
  Future<DateTime?> getLastPullCursorUtc() async => _lastPullCursor;

  @override
  Future<void> setLastPullCursorUtc(DateTime cursorUtc) async {
    _lastPullCursor = cursorUtc;
  }

  void _emit() {
    if (!_ordersController.isClosed) {
      _ordersController.add(_orders.values.where((o) => !o.isDeleted).toList());
    }
    if (!_outboxController.isClosed) {
      _outboxController.add(List.unmodifiable(_outbox));
    }
  }
}

class _FakeConnectivity implements ConnectivityMonitor {
  _FakeConnectivity({bool initialOnline = true}) : _online = initialOnline;

  bool _online;
  final _controller = StreamController<bool>.broadcast();

  void setOnline(bool online) {
    _online = online;
    _controller.add(online);
  }

  @override
  Future<bool> isOnline() async => _online;

  @override
  Stream<bool> watchOnlineStatus() => _controller.stream;
}

class _FakeSyncApiGateway implements SyncApiGateway {
  Future<SyncPushApiResponse> Function(
    String deviceId,
    List<OutboxMutationRecord> mutations,
  )? onPush;

  Future<SyncPullApiResponse> Function(DateTime? sinceUtc, int limit)? onPull;

  final List<List<OutboxMutationRecord>> pushedBatches = [];

  @override
  Future<SyncPushApiResponse> pushMutations({
    required String deviceId,
    required List<OutboxMutationRecord> mutations,
    ConflictResolutionStrategy defaultStrategy =
        ConflictResolutionStrategy.mergeNotes,
  }) async {
    pushedBatches.add(List<OutboxMutationRecord>.from(mutations));
    if (onPush != null) {
      return onPush!(deviceId, mutations);
    }
    return SyncPushApiResponse(
      deviceId: deviceId,
      serverTimestampUtc: DateTime.utc(2026, 11, 28, 12, 0, 0),
      appliedCount: 0,
      duplicateIgnoredCount: 0,
      conflictResolvedCount: 0,
      results: const [],
    );
  }

  @override
  Future<SyncPullApiResponse> pullChanges({
    DateTime? sinceUtc,
    int limit = 100,
  }) async {
    if (onPull != null) {
      return onPull!(sinceUtc, limit);
    }
    return SyncPullApiResponse(
      serverTimestampUtc: DateTime.utc(2026, 11, 28, 12, 5, 0),
      sinceUtc: sinceUtc,
      hasMore: false,
      changes: const [],
    );
  }
}

void main() {
  late _InMemoryLocalSyncStore store;
  late _FakeConnectivity connectivity;
  late _FakeSyncApiGateway api;
  late DateTime clockUtc;
  late SyncEngine engine;

  setUp(() {
    store = _InMemoryLocalSyncStore();
    connectivity = _FakeConnectivity(initialOnline: false);
    api = _FakeSyncApiGateway();
    clockUtc = DateTime.utc(2026, 11, 28, 12, 0, 0);
    engine = SyncEngine(
      store: store,
      apiClient: api,
      connectivity: connectivity,
      config: const SyncConfig(
        apiBaseUrl: 'http://localhost:8080',
        deviceId: 'test-device-01',
        baseBackoff: Duration(seconds: 2),
        maxBackoff: Duration(seconds: 60),
      ),
      clock: () => clockUtc,
    );
  });

  tearDown(() async {
    await engine.dispose();
  });

  WorkOrderRecord sampleOrder({
    String id = '11111111-1111-1111-1111-111111111010',
    int version = 0,
    String notes = 'Offline inspection note',
  }) {
    return WorkOrderRecord(
      id: id,
      orderCode: 'WO-TEST-01',
      customerName: 'Valley Energy',
      siteAddress: '100 Grid St',
      technicianName: 'Elena Rivera',
      status: WorkOrderStatus.inProgress,
      priority: WorkOrderPriority.high,
      notes: notes,
      checklistJson: '[{"label":"Lockout","completed":true}]',
      latitude: 32.715736,
      longitude: -117.161087,
      version: version,
      syncBadge: LocalSyncBadge.pending,
      updatedAtUtc: clockUtc,
    );
  }

  test('queues offline work order locally when disconnected', () async {
    final order = sampleOrder();
    final mutationId = await engine.enqueueWorkOrderSave(
      order: order,
      isNew: true,
    );

    expect(mutationId, isNotEmpty);
    expect(store.currentOutbox, hasLength(1));
    expect(store.currentOutbox.first.clientMutationId, mutationId);
    expect(store.currentOutbox.first.operation, SyncOperationType.create);
    expect(api.pushedBatches, isEmpty);

    final offlineReport = await engine.syncNow();
    expect(offlineReport.succeeded, isFalse);
    expect(store.currentOutbox, hasLength(1));
  });

  test('handles idempotent retry using persistent ClientMutationId after transient error', () async {
    final order = sampleOrder();
    final mutationId = await engine.enqueueWorkOrderSave(
      order: order,
      isNew: true,
    );

    connectivity.setOnline(true);

    // Attempt 1 fails with transient 503 after server actually applied mutation
    api.onPush = (deviceId, mutations) async {
      throw const SyncApiException(
        statusCode: 503,
        message: 'Gateway timeout during response delivery',
      );
    };

    final failedReport = await engine.syncNow();
    expect(failedReport.succeeded, isFalse);
    expect(store.currentOutbox, hasLength(1));
    expect(store.currentOutbox.first.status, OutboxEntryStatus.failed);
    expect(store.currentOutbox.first.retryCount, 1);
    expect(
      store.currentOutbox.first.nextRetryAtUtc,
      clockUtc.add(const Duration(seconds: 2)),
    );

    // Advance past exponential backoff window; server recognizes duplicate ClientMutationId
    clockUtc = clockUtc.add(const Duration(seconds: 3));
    api.onPush = (deviceId, mutations) async {
      expect(mutations.single.clientMutationId, mutationId);
      return SyncPushApiResponse(
        deviceId: deviceId,
        serverTimestampUtc: clockUtc,
        appliedCount: 0,
        duplicateIgnoredCount: 1,
        conflictResolvedCount: 0,
        results: [
          SyncMutationApiResult(
            clientMutationId: mutationId,
            entityId: order.id,
            operation: SyncOperationType.create,
            outcome: 'DuplicateIgnored',
            serverVersion: 1,
            serverState: order.copyWith(
              version: 1,
              syncBadge: LocalSyncBadge.synced,
            ),
          ),
        ],
      );
    };

    final retryReport = await engine.syncNow();
    expect(retryReport.succeeded, isTrue);
    expect(retryReport.pushedDuplicatesIgnored, 1);
    expect(store.currentOutbox, isEmpty);

    final reconciled = await store.getOrderById(order.id);
    expect(reconciled, isNotNull);
    expect(reconciled!.version, 1);
    expect(reconciled.syncBadge, LocalSyncBadge.synced);
  });

  test('reconciles server conflict resolution and stores merged state locally', () async {
    final order = sampleOrder(version: 1, notes: 'Technician offline reading');
    final mutationId = await engine.enqueueWorkOrderSave(
      order: order,
      isNew: false,
      conflictStrategy: ConflictResolutionStrategy.mergeNotes,
    );

    connectivity.setOnline(true);
    api.onPush = (deviceId, mutations) async {
      return SyncPushApiResponse(
        deviceId: deviceId,
        serverTimestampUtc: clockUtc,
        appliedCount: 0,
        duplicateIgnoredCount: 0,
        conflictResolvedCount: 1,
        results: [
          SyncMutationApiResult(
            clientMutationId: mutationId,
            entityId: order.id,
            operation: SyncOperationType.update,
            outcome: 'ConflictResolved',
            serverVersion: 3,
            serverState: order.copyWith(
              version: 3,
              notes: 'Server note\n--- [Merged Offline Note] ---\nTechnician offline reading',
            ),
            conflict: const SyncConflictApiDetail(
              strategy: ConflictResolutionStrategy.mergeNotes,
              clientBaseVersion: 1,
              previousServerVersion: 2,
              resolvedServerVersion: 3,
              summary: 'Merged offline notes into server state (v2 -> v3).',
            ),
          ),
        ],
      );
    };

    final report = await engine.syncNow();
    expect(report.succeeded, isTrue);
    expect(report.pushedConflictsResolved, 1);
    expect(store.currentOutbox, isEmpty);

    final localOrder = await store.getOrderById(order.id);
    expect(localOrder!.version, 3);
    expect(localOrder.syncBadge, LocalSyncBadge.conflicted);
    expect(localOrder.lastConflictSummary, contains('v2 -> v3'));
    expect(localOrder.notes, contains('Server note'));
    expect(localOrder.notes, contains('Technician offline reading'));
  });

  test('applies incremental delta pull including soft-deleted tombstones', () async {
    final active = sampleOrder(id: '11111111-1111-1111-1111-111111111021', version: 1);
    await store.applyAuthoritativeServerOrder(active);

    connectivity.setOnline(true);
    api.onPull = (sinceUtc, limit) async {
      return SyncPullApiResponse(
        serverTimestampUtc: clockUtc.add(const Duration(minutes: 1)),
        sinceUtc: sinceUtc,
        hasMore: false,
        changes: [
          active.copyWith(
            version: 2,
            deletedAtUtc: clockUtc.add(const Duration(seconds: 30)),
            updatedAtUtc: clockUtc.add(const Duration(seconds: 30)),
          ),
        ],
      );
    };

    final report = await engine.syncNow();
    expect(report.succeeded, isTrue);
    expect(report.pulledChanges, 1);
    expect(report.pulledTombstones, 1);
    expect(await store.listActiveOrders(), isEmpty);
    expect(store.rawOrder(active.id)!.isDeleted, isTrue);
  });
}
