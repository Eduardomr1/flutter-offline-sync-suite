import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:uuid/uuid.dart';

import '../../../core/config/sync_config.dart';
import '../../../core/database/app_database.dart';
import '../../../core/network/sync_api_client.dart';
import '../../../core/sync/attachment_outbox_service.dart';
import '../../../core/sync/conflict_resolution_service.dart';
import '../../../core/sync/local_sync_store.dart';
import '../../../core/sync/sync_engine.dart';
import '../../../core/sync/sync_models.dart';

final syncConfigProvider = Provider<SyncConfig>((ref) {
  return SyncConfig.fromEnvironment();
});

final appDatabaseProvider = Provider<AppDatabase>((ref) {
  final db = AppDatabase();
  ref.onDispose(() {
    unawaited(db.close());
  });
  return db;
});

final localSyncStoreProvider = Provider<LocalSyncStore>((ref) {
  return ref.watch(appDatabaseProvider);
});

final syncApiClientProvider = Provider<SyncApiClient>((ref) {
  final config = ref.watch(syncConfigProvider);
  final client = SyncApiClient(baseUrl: config.apiBaseUrl);
  ref.onDispose(client.dispose);
  return client;
});

final attachmentOutboxServiceProvider =
    Provider<AttachmentOutboxService>((ref) {
  final config = ref.watch(syncConfigProvider);
  return AttachmentOutboxService(
    store: ref.watch(appDatabaseProvider),
    gateway: ref.watch(syncApiClientProvider),
    deviceId: config.deviceId,
  );
});

final conflictResolutionServiceProvider =
    Provider<ConflictResolutionService>((ref) {
  return ConflictResolutionService(
    gateway: ref.watch(syncApiClientProvider),
  );
});

final connectivityMonitorProvider = Provider<ConnectivityMonitor>((ref) {
  return DeviceConnectivityMonitor();
});

final syncEngineProvider = Provider<SyncEngine>((ref) {
  final engine = SyncEngine(
    store: ref.watch(localSyncStoreProvider),
    apiClient: ref.watch(syncApiClientProvider),
    connectivity: ref.watch(connectivityMonitorProvider),
    config: ref.watch(syncConfigProvider),
  );
  engine.startListening();
  ref.onDispose(() {
    unawaited(engine.dispose());
  });
  return engine;
});

final onlineStatusProvider = StreamProvider<bool>((ref) async* {
  final monitor = ref.watch(connectivityMonitorProvider);
  yield await monitor.isOnline();
  yield* monitor.watchOnlineStatus();
});

final activeOrdersProvider = StreamProvider<List<WorkOrderRecord>>((ref) {
  return ref.watch(localSyncStoreProvider).watchActiveOrders();
});

final outboxEntriesProvider = StreamProvider<List<OutboxMutationRecord>>((ref) {
  return ref.watch(localSyncStoreProvider).watchOutboxEntries();
});

class SyncStatusState {
  const SyncStatusState({
    this.isSyncing = false,
    this.lastReport,
  });

  final bool isSyncing;
  final SyncCycleReport? lastReport;

  SyncStatusState copyWith({
    bool? isSyncing,
    SyncCycleReport? lastReport,
  }) {
    return SyncStatusState(
      isSyncing: isSyncing ?? this.isSyncing,
      lastReport: lastReport ?? this.lastReport,
    );
  }
}

class SyncControllerNotifier extends Notifier<SyncStatusState> {
  static const Uuid _uuid = Uuid();

  @override
  SyncStatusState build() {
    return const SyncStatusState();
  }

  Future<SyncCycleReport> triggerManualSync({
    bool forceRetryFailed = false,
  }) async {
    state = state.copyWith(isSyncing: true);
    final engine = ref.read(syncEngineProvider);
    final report = await engine.syncNow(forceRetryFailed: forceRetryFailed);
    state = SyncStatusState(isSyncing: false, lastReport: report);
    return report;
  }

  Future<void> saveWorkOrderOffline({
    WorkOrderRecord? existing,
    required String orderCode,
    required String customerName,
    required String siteAddress,
    required String technicianName,
    required WorkOrderStatus status,
    required WorkOrderPriority priority,
    required String notes,
    required List<ChecklistItem> checklist,
    double? latitude,
    double? longitude,
    ConflictResolutionStrategy conflictStrategy =
        ConflictResolutionStrategy.mergeNotes,
  }) async {
    final nowUtc = DateTime.now().toUtc();
    final isNew = existing == null;
    final record = WorkOrderRecord(
      id: existing?.id ?? _uuid.v4(),
      orderCode: orderCode.trim().toUpperCase(),
      customerName: customerName.trim(),
      siteAddress: siteAddress.trim(),
      technicianName: technicianName.trim(),
      status: status,
      priority: priority,
      notes: notes.trim(),
      checklistJson: ChecklistItem.encodeList(checklist),
      latitude: latitude,
      longitude: longitude,
      version: existing?.version ?? 0,
      syncBadge: LocalSyncBadge.pending,
      updatedAtUtc: nowUtc,
    );

    await ref.read(syncEngineProvider).enqueueWorkOrderSave(
          order: record,
          isNew: isNew,
          conflictStrategy: conflictStrategy,
        );
  }

  Future<void> softDeleteWorkOrderOffline(WorkOrderRecord order) async {
    await ref.read(syncEngineProvider).enqueueWorkOrderDelete(order: order);
  }
}

final syncControllerProvider =
    NotifierProvider<SyncControllerNotifier, SyncStatusState>(
  SyncControllerNotifier.new,
);

class PendingConflictsNotifier extends Notifier<List<ConflictItem>> {
  @override
  List<ConflictItem> build() {
    return const <ConflictItem>[];
  }

  Future<List<ConflictItem>> refresh() async {
    final service = ref.read(conflictResolutionServiceProvider);
    final items = await service.loadPendingConflicts();
    state = items;
    return items;
  }

  Future<ConflictItem> resolve({
    required String conflictId,
    required ConflictResolutionChoice choice,
    required String resolvedBy,
    String? resolutionNotes,
  }) async {
    final service = ref.read(conflictResolutionServiceProvider);
    final resolved = await service.resolveConflict(
      conflictId: conflictId,
      choice: choice,
      resolvedBy: resolvedBy,
      resolutionNotes: resolutionNotes,
    );
    state = state.where((item) => item.id != conflictId).toList();
    return resolved;
  }
}

final pendingConflictsProvider =
    NotifierProvider<PendingConflictsNotifier, List<ConflictItem>>(
  PendingConflictsNotifier.new,
);
