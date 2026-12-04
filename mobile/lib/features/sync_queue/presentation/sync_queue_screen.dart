import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/sync/conflict_resolution_service.dart';
import '../../../core/sync/sync_models.dart';
import '../../orders/providers/orders_providers.dart';

class SyncQueueScreen extends ConsumerWidget {
  const SyncQueueScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final outboxAsync = ref.watch(outboxEntriesProvider);
    final syncState = ref.watch(syncControllerProvider);
    final pendingConflicts = ref.watch(pendingConflictsProvider);

    return Scaffold(
      appBar: AppBar(
        title: const Text('Offline Sync Outbox'),
        actions: [
          TextButton.icon(
            onPressed: syncState.isSyncing
                ? null
                : () async {
                    final messenger = ScaffoldMessenger.of(context);
                    final report = await ref
                        .read(syncControllerProvider.notifier)
                        .triggerManualSync(forceRetryFailed: true);
                    if (!context.mounted) return;
                    final summary = report.succeeded
                        ? 'Sync completed: ${report.pushedApplied} applied, ${report.pushedDuplicatesIgnored} duplicates ignored, ${report.pushedConflictsResolved} conflicts reconciled'
                        : report.errorMessage ?? 'Sync deferred';
                    messenger.showSnackBar(SnackBar(content: Text(summary)));
                  },
            icon: const Icon(Icons.sync),
            label: const Text('Sync Now'),
          ),
        ],
      ),
      body: Column(
        children: [
          _DeviceTelemetryCard(
            deviceId: ref.watch(syncConfigProvider).deviceId,
            onSendHeartbeat: () async {
              final messenger = ScaffoldMessenger.of(context);
              final pendingCount = outboxAsync.valueOrNull?.length ?? 0;
              try {
                await ref
                    .read(attachmentOutboxServiceProvider)
                    .reportDeviceHeartbeat(
                      platform: 'Android',
                      appVersion: '1.1.0',
                      pendingOutboxCount: pendingCount,
                      totalSyncedMutations:
                          syncState.lastReport?.pushedApplied ?? 0,
                    );
                final attachReport = await ref
                    .read(attachmentOutboxServiceProvider)
                    .flushPendingAttachments();
                if (!context.mounted) return;
                messenger.showSnackBar(
                  SnackBar(
                    content: Text(
                      'Device heartbeat sent • Attachments synced: ${attachReport.uploadedCount} uploaded, ${attachReport.failedCount} failed',
                    ),
                  ),
                );
              } catch (err) {
                if (!context.mounted) return;
                messenger.showSnackBar(
                  SnackBar(content: Text('Telemetry check-in deferred: $err')),
                );
              }
            },
          ),
          if (syncState.lastReport != null)
            _LastCycleCard(report: syncState.lastReport!),
          _ConflictAlertBanner(
            pendingConflicts: pendingConflicts,
            onRefresh: () async {
              final messenger = ScaffoldMessenger.of(context);
              try {
                final loaded = await ref
                    .read(pendingConflictsProvider.notifier)
                    .refresh();
                if (!context.mounted) return;
                messenger.showSnackBar(
                  SnackBar(
                    content: Text(
                      'Conflict audit refreshed: ${loaded.length} pending conflict(s)',
                    ),
                  ),
                );
              } catch (err) {
                if (!context.mounted) return;
                messenger.showSnackBar(
                  SnackBar(content: Text('Conflict audit unavailable: $err')),
                );
              }
            },
            onResolveOldest: pendingConflicts.isEmpty
                ? null
                : () async {
                    final messenger = ScaffoldMessenger.of(context);
                    final target = pendingConflicts.first;
                    final deviceId = ref.read(syncConfigProvider).deviceId;
                    try {
                      await ref.read(pendingConflictsProvider.notifier).resolve(
                            conflictId: target.id,
                            choice: ConflictResolutionChoice.mergeNotes,
                            resolvedBy: deviceId,
                            resolutionNotes: 'Merged from mobile sync queue',
                          );
                      if (!context.mounted) return;
                      messenger.showSnackBar(
                        SnackBar(
                          content: Text(
                            'Conflict ${target.id} resolved via Merge Notes',
                          ),
                        ),
                      );
                    } catch (err) {
                      if (!context.mounted) return;
                      messenger.showSnackBar(
                        SnackBar(
                          content: Text('Unable to resolve conflict: $err'),
                        ),
                      );
                    }
                  },
          ),
          Expanded(
            child: outboxAsync.when(
              loading: () => const Center(child: CircularProgressIndicator()),
              error: (err, _) => Center(
                child: Text('Error inspecting outbox: $err'),
              ),
              data: (entries) {
                if (entries.isEmpty) {
                  return const Center(
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        Icon(Icons.cloud_done, size: 48),
                        SizedBox(height: 12),
                        Text('Outbox is empty — all local mutations synced.'),
                      ],
                    ),
                  );
                }

                return ListView.separated(
                  padding: const EdgeInsets.all(16),
                  itemCount: entries.length,
                  separatorBuilder: (context, index) => const SizedBox(height: 10),
                  itemBuilder: (context, index) {
                    final item = entries[index];
                    return _OutboxEntryCard(entry: item);
                  },
                );
              },
            ),
          ),
        ],
      ),
    );
  }
}

class _DeviceTelemetryCard extends StatelessWidget {
  const _DeviceTelemetryCard({
    required this.deviceId,
    required this.onSendHeartbeat,
  });

  final String deviceId;
  final Future<void> Function() onSendHeartbeat;

  @override
  Widget build(BuildContext context) {
    return Card(
      margin: const EdgeInsets.fromLTRB(16, 12, 16, 0),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Row(
          children: [
            const Icon(Icons.perm_device_information),
            const SizedBox(width: 10),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    'Device: $deviceId',
                    style: Theme.of(context).textTheme.titleSmall,
                  ),
                  Text(
                    'Offline SHA-256 attachment queue & fleet heartbeat telemetry',
                    style: Theme.of(context).textTheme.bodySmall,
                  ),
                ],
              ),
            ),
            TextButton.icon(
              onPressed: onSendHeartbeat,
              icon: const Icon(Icons.cloud_upload_outlined),
              label: const Text('Check-in'),
            ),
          ],
        ),
      ),
    );
  }
}

class _LastCycleCard extends StatelessWidget {
  const _LastCycleCard({required this.report});

  final SyncCycleReport report;

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final bg = report.succeeded
        ? scheme.secondaryContainer
        : scheme.errorContainer;
    final fg = report.succeeded
        ? scheme.onSecondaryContainer
        : scheme.onErrorContainer;

    return Container(
      width: double.infinity,
      margin: const EdgeInsets.fromLTRB(16, 12, 16, 4),
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(12),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            report.succeeded
                ? 'Last Sync Succeeded'
                : 'Last Sync Interrupted',
            style: Theme.of(context)
                .textTheme
                .titleSmall
                ?.copyWith(color: fg),
          ),
          const SizedBox(height: 4),
          Text(
            'Applied: ${report.pushedApplied} | Duplicates Ignored: ${report.pushedDuplicatesIgnored} | Conflicts: ${report.pushedConflictsResolved} | Pulled: ${report.pulledChanges} (${report.pulledTombstones} tombstones)',
            style: Theme.of(context).textTheme.bodySmall?.copyWith(color: fg),
          ),
          if (report.errorMessage != null) ...[
            const SizedBox(height: 4),
            Text(
              report.errorMessage!,
              style: Theme.of(context).textTheme.bodySmall?.copyWith(color: fg),
            ),
          ],
        ],
      ),
    );
  }
}

class _OutboxEntryCard extends StatelessWidget {
  const _OutboxEntryCard({required this.entry});

  final OutboxMutationRecord entry;

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final statusColor = switch (entry.status) {
      OutboxEntryStatus.pending => scheme.primaryContainer,
      OutboxEntryStatus.syncing => scheme.secondaryContainer,
      OutboxEntryStatus.failed => scheme.errorContainer,
      OutboxEntryStatus.conflicted => scheme.tertiaryContainer,
    };

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    '${entry.operation.apiValue.toUpperCase()} • Entity ${entry.entityId.substring(0, entry.entityId.length > 8 ? 8 : entry.entityId.length)}',
                    style: Theme.of(context).textTheme.titleSmall,
                  ),
                ),
                Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 10,
                    vertical: 4,
                  ),
                  decoration: BoxDecoration(
                    color: statusColor,
                    borderRadius: BorderRadius.circular(12),
                  ),
                  child: Text(
                    entry.status.dbValue.toUpperCase(),
                    style: Theme.of(context).textTheme.labelSmall,
                  ),
                ),
              ],
            ),
            const SizedBox(height: 6),
            Text(
              'Idempotency Key: ${entry.clientMutationId}',
              style: Theme.of(context).textTheme.bodySmall,
            ),
            const SizedBox(height: 4),
            Text(
              'Base Version: v${entry.baseVersion} • Policy: ${entry.conflictStrategy.apiValue} • Retries: ${entry.retryCount}',
              style: Theme.of(context).textTheme.bodySmall,
            ),
            if (entry.nextRetryAtUtc != null) ...[
              const SizedBox(height: 4),
              Text(
                'Next Backoff Retry (UTC): ${entry.nextRetryAtUtc!.toIso8601String()}',
                style: Theme.of(context).textTheme.bodySmall,
              ),
            ],
            if (entry.lastError != null) ...[
              const SizedBox(height: 8),
              Text(
                entry.lastError!,
                style: Theme.of(context)
                    .textTheme
                    .bodySmall
                    ?.copyWith(color: scheme.error),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _ConflictAlertBanner extends StatelessWidget {
  const _ConflictAlertBanner({
    required this.pendingConflicts,
    required this.onRefresh,
    required this.onResolveOldest,
  });

  final List<ConflictItem> pendingConflicts;
  final Future<void> Function() onRefresh;
  final Future<void> Function()? onResolveOldest;

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final hasPending = pendingConflicts.isNotEmpty;
    final containerColor =
        hasPending ? scheme.tertiaryContainer : scheme.surfaceContainerHighest;
    final foregroundColor =
        hasPending ? scheme.onTertiaryContainer : scheme.onSurfaceVariant;

    return Card(
      color: containerColor,
      margin: const EdgeInsets.fromLTRB(16, 8, 16, 4),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Row(
          children: [
            Icon(
              hasPending
                  ? Icons.warning_amber_rounded
                  : Icons.verified_outlined,
              color: foregroundColor,
            ),
            const SizedBox(width: 10),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    hasPending
                        ? '${pendingConflicts.length} Sync Conflict(s) Pending Review'
                        : 'Conflict Audit Trail Clear',
                    style: Theme.of(context)
                        .textTheme
                        .titleSmall
                        ?.copyWith(color: foregroundColor),
                  ),
                  Text(
                    hasPending
                        ? pendingConflicts.first.conflictReason
                        : 'Pull pending conflicts from /api/v1/conflicts',
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: Theme.of(context)
                        .textTheme
                        .bodySmall
                        ?.copyWith(color: foregroundColor),
                  ),
                ],
              ),
            ),
            TextButton(
              onPressed: onRefresh,
              child: const Text('Check'),
            ),
            if (onResolveOldest != null)
              FilledButton.tonal(
                onPressed: onResolveOldest,
                child: const Text('Merge'),
              ),
          ],
        ),
      ),
    );
  }
}
