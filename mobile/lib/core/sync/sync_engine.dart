import 'dart:async';
import 'dart:math';

import 'package:connectivity_plus/connectivity_plus.dart';
import 'package:uuid/uuid.dart';

import '../config/sync_config.dart';
import '../network/sync_api_client.dart';
import 'local_sync_store.dart';
import 'sync_models.dart';

abstract interface class ConnectivityMonitor {
  Future<bool> isOnline();
  Stream<bool> watchOnlineStatus();
}

class DeviceConnectivityMonitor implements ConnectivityMonitor {
  DeviceConnectivityMonitor({Connectivity? connectivity})
      : _connectivity = connectivity ?? Connectivity();

  final Connectivity _connectivity;

  @override
  Future<bool> isOnline() async {
    final results = await _connectivity.checkConnectivity();
    return _hasConnection(results);
  }

  @override
  Stream<bool> watchOnlineStatus() {
    return _connectivity.onConnectivityChanged
        .map(_hasConnection)
        .distinct();
  }

  bool _hasConnection(List<ConnectivityResult> results) {
    return results.any((result) => result != ConnectivityResult.none);
  }
}

class SyncEngine {
  SyncEngine({
    required LocalSyncStore store,
    required SyncApiGateway apiClient,
    required ConnectivityMonitor connectivity,
    required SyncConfig config,
    Uuid? uuid,
    DateTime Function()? clock,
  })  : _store = store,
        _apiClient = apiClient,
        _connectivity = connectivity,
        _config = config,
        _uuid = uuid ?? const Uuid(),
        _clock = clock ?? (() => DateTime.now().toUtc());

  final LocalSyncStore _store;
  final SyncApiGateway _apiClient;
  final ConnectivityMonitor _connectivity;
  final SyncConfig _config;
  final Uuid _uuid;
  final DateTime Function() _clock;

  StreamSubscription<bool>? _connectivitySub;
  bool _isSyncing = false;
  final _reportController = StreamController<SyncCycleReport>.broadcast();

  Stream<SyncCycleReport> get reports => _reportController.stream;
  bool get isSyncing => _isSyncing;

  void startListening() {
    _connectivitySub ??= _connectivity.watchOnlineStatus().listen((online) {
      if (online) {
        unawaited(syncNow());
      }
    });
  }

  Future<void> dispose() async {
    await _connectivitySub?.cancel();
    _connectivitySub = null;
    await _reportController.close();
  }

  Future<String> enqueueWorkOrderSave({
    required WorkOrderRecord order,
    required bool isNew,
    ConflictResolutionStrategy conflictStrategy =
        ConflictResolutionStrategy.mergeNotes,
  }) async {
    final mutationId = _uuid.v4();
    final nowUtc = _clock();

    await _store.upsertOrderAndEnqueueMutation(
      order: order.copyWith(
        syncBadge: LocalSyncBadge.pending,
        updatedAtUtc: nowUtc,
      ),
      operation: isNew ? SyncOperationType.create : SyncOperationType.update,
      baseVersion: isNew ? 0 : order.version,
      clientMutationId: mutationId,
      conflictStrategy: conflictStrategy,
      nowUtc: nowUtc,
    );

    if (await _connectivity.isOnline()) {
      unawaited(syncNow());
    }

    return mutationId;
  }

  Future<String> enqueueWorkOrderDelete({
    required WorkOrderRecord order,
    ConflictResolutionStrategy conflictStrategy =
        ConflictResolutionStrategy.clientWins,
  }) async {
    final mutationId = _uuid.v4();
    final nowUtc = _clock();

    await _store.softDeleteOrderAndEnqueueMutation(
      orderId: order.id,
      baseVersion: order.version,
      clientMutationId: mutationId,
      conflictStrategy: conflictStrategy,
      nowUtc: nowUtc,
    );

    if (await _connectivity.isOnline()) {
      unawaited(syncNow());
    }

    return mutationId;
  }

  Duration computeBackoffDelay(int retryCount) {
    final exponent = max(0, min(retryCount - 1, 10));
    final factor = pow(2, exponent).toInt();
    final rawMs = _config.baseBackoff.inMilliseconds * factor;
    final clampedMs = min(rawMs, _config.maxBackoff.inMilliseconds);
    return Duration(milliseconds: clampedMs);
  }

  Future<SyncCycleReport> syncNow({bool forceRetryFailed = false}) async {
    final startedAt = _clock();
    if (_isSyncing) {
      return SyncCycleReport(
        startedAtUtc: startedAt,
        completedAtUtc: _clock(),
        pushedApplied: 0,
        pushedDuplicatesIgnored: 0,
        pushedConflictsResolved: 0,
        pulledChanges: 0,
        pulledTombstones: 0,
      );
    }

    final online = await _connectivity.isOnline();
    if (!online) {
      final offlineReport = SyncCycleReport(
        startedAtUtc: startedAt,
        completedAtUtc: _clock(),
        pushedApplied: 0,
        pushedDuplicatesIgnored: 0,
        pushedConflictsResolved: 0,
        pulledChanges: 0,
        pulledTombstones: 0,
        errorMessage: 'Device is offline; mutations remain queued locally.',
      );
      _emitReport(offlineReport);
      return offlineReport;
    }

    _isSyncing = true;
    var applied = 0;
    var duplicates = 0;
    var conflicts = 0;
    var pulledChanges = 0;
    var pulledTombstones = 0;

    try {
      if (forceRetryFailed) {
        await _store.resetFailedOutboxEntries(_clock());
      }

      // Phase 1: Push due local outbox mutations using persistent ClientMutationIds.
      final dueMutations = await _store.getDueOutboxEntries(
        _clock(),
        includeAllFailed: forceRetryFailed,
      );

      if (dueMutations.isNotEmpty) {
        final mutationIds =
            dueMutations.map((m) => m.clientMutationId).toList();
        await _store.markOutboxSyncing(mutationIds, _clock());

        try {
          final pushResponse = await _apiClient.pushMutations(
            deviceId: _config.deviceId,
            mutations: dueMutations,
          );

          for (final result in pushResponse.results) {
            if (result.isApplied) {
              applied++;
              await _store.removeOutboxEntry(result.clientMutationId);
              if (result.serverState != null) {
                await _store.applyAuthoritativeServerOrder(
                  result.serverState!,
                  badge: LocalSyncBadge.synced,
                );
              }
            } else if (result.isDuplicateIgnored) {
              duplicates++;
              await _store.removeOutboxEntry(result.clientMutationId);
              if (result.serverState != null) {
                await _store.applyAuthoritativeServerOrder(
                  result.serverState!,
                  badge: LocalSyncBadge.synced,
                );
              }
            } else if (result.isConflictResolved) {
              conflicts++;
              final summary = result.conflict?.summary ??
                  'Resolved server version conflict (v${result.serverVersion}).';
              await _store.removeOutboxEntry(result.clientMutationId);
              if (result.serverState != null) {
                await _store.applyAuthoritativeServerOrder(
                  result.serverState!,
                  badge: LocalSyncBadge.conflicted,
                  conflictSummary: summary,
                );
              }
            }
          }
        } catch (error) {
          final now = _clock();
          for (final item in dueMutations) {
            final nextRetry = item.retryCount + 1;
            final delay = computeBackoffDelay(nextRetry);
            await _store.markOutboxFailed(
              clientMutationId: item.clientMutationId,
              nextRetryCount: nextRetry,
              nextRetryAtUtc: now.add(delay),
              errorMessage: error.toString(),
              nowUtc: now,
            );
          }

          final failureReport = SyncCycleReport(
            startedAtUtc: startedAt,
            completedAtUtc: _clock(),
            pushedApplied: applied,
            pushedDuplicatesIgnored: duplicates,
            pushedConflictsResolved: conflicts,
            pulledChanges: pulledChanges,
            pulledTombstones: pulledTombstones,
            errorMessage: error.toString(),
          );
          _emitReport(failureReport);
          return failureReport;
        }
      }

      // Phase 2: Incremental delta pull (including soft-deleted tombstones).
      var cursor = await _store.getLastPullCursorUtc();
      var hasMore = true;
      while (hasMore) {
        final pullResponse = await _apiClient.pullChanges(
          sinceUtc: cursor,
          limit: _config.pullPageSize,
        );

        for (final change in pullResponse.changes) {
          pulledChanges++;
          if (change.isDeleted) {
            pulledTombstones++;
          }
          await _store.applyAuthoritativeServerOrder(
            change,
            badge: LocalSyncBadge.synced,
          );
        }

        cursor = pullResponse.serverTimestampUtc;
        await _store.setLastPullCursorUtc(cursor);
        hasMore = pullResponse.hasMore && pullResponse.changes.isNotEmpty;
      }

      final successReport = SyncCycleReport(
        startedAtUtc: startedAt,
        completedAtUtc: _clock(),
        pushedApplied: applied,
        pushedDuplicatesIgnored: duplicates,
        pushedConflictsResolved: conflicts,
        pulledChanges: pulledChanges,
        pulledTombstones: pulledTombstones,
      );
      _emitReport(successReport);
      return successReport;
    } catch (error) {
      final errorReport = SyncCycleReport(
        startedAtUtc: startedAt,
        completedAtUtc: _clock(),
        pushedApplied: applied,
        pushedDuplicatesIgnored: duplicates,
        pushedConflictsResolved: conflicts,
        pulledChanges: pulledChanges,
        pulledTombstones: pulledTombstones,
        errorMessage: error.toString(),
      );
      _emitReport(errorReport);
      return errorReport;
    } finally {
      _isSyncing = false;
    }
  }

  void _emitReport(SyncCycleReport report) {
    if (!_reportController.isClosed) {
      _reportController.add(report);
    }
  }
}
