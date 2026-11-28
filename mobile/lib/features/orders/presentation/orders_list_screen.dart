import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/sync/sync_models.dart';
import '../providers/orders_providers.dart';
import 'order_form_screen.dart';

class OrdersListScreen extends ConsumerStatefulWidget {
  const OrdersListScreen({super.key});

  @override
  ConsumerState<OrdersListScreen> createState() => _OrdersListScreenState();
}

class _OrdersListScreenState extends ConsumerState<OrdersListScreen> {
  WorkOrderStatus? _statusFilter;
  String _searchQuery = '';

  @override
  Widget build(BuildContext context) {
    final ordersAsync = ref.watch(activeOrdersProvider);
    final onlineAsync = ref.watch(onlineStatusProvider);
    final syncState = ref.watch(syncControllerProvider);
    final isOnline = onlineAsync.maybeWhen(
      data: (online) => online,
      orElse: () => false,
    );

    return Scaffold(
      appBar: AppBar(
        title: const Text('Field Work Orders'),
        actions: [
          IconButton(
            tooltip: 'Sync Now',
            onPressed: syncState.isSyncing
                ? null
                : () async {
                    final messenger = ScaffoldMessenger.of(context);
                    final report = await ref
                        .read(syncControllerProvider.notifier)
                        .triggerManualSync();
                    if (!mounted) return;
                    final text = report.succeeded
                        ? 'Synced: ${report.pushedApplied} pushed, ${report.pulledChanges} pulled, ${report.pushedConflictsResolved} conflicts'
                        : report.errorMessage ?? 'Sync postponed (offline)';
                    messenger.showSnackBar(SnackBar(content: Text(text)));
                  },
            icon: syncState.isSyncing
                ? const SizedBox(
                    width: 18,
                    height: 18,
                    child: CircularProgressIndicator(strokeWidth: 2),
                  )
                : const Icon(Icons.sync),
          ),
        ],
      ),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: () {
          Navigator.of(context).push(
            MaterialPageRoute<void>(
              builder: (_) => const OrderFormScreen(),
            ),
          );
        },
        icon: const Icon(Icons.add),
        label: const Text('New Offline Order'),
      ),
      body: Column(
        children: [
          _ConnectivityBanner(isOnline: isOnline),
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
            child: TextField(
              decoration: const InputDecoration(
                prefixIcon: Icon(Icons.search),
                hintText: 'Filter by code, customer, or technician...',
                border: OutlineInputBorder(),
                isDense: true,
              ),
              onChanged: (value) {
                setState(() {
                  _searchQuery = value.trim().toLowerCase();
                });
              },
            ),
          ),
          SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 4),
            child: Row(
              children: [
                FilterChip(
                  label: const Text('All'),
                  selected: _statusFilter == null,
                  onSelected: (_) => setState(() => _statusFilter = null),
                ),
                const SizedBox(width: 8),
                for (final status in WorkOrderStatus.values) ...[
                  FilterChip(
                    label: Text(status.label),
                    selected: _statusFilter == status,
                    onSelected: (_) => setState(() => _statusFilter = status),
                  ),
                  const SizedBox(width: 8),
                ],
              ],
            ),
          ),
          Expanded(
            child: ordersAsync.when(
              loading: () => const Center(child: CircularProgressIndicator()),
              error: (err, _) => Center(
                child: Padding(
                  padding: const EdgeInsets.all(24),
                  child: Text('Failed to read local SQLite database: $err'),
                ),
              ),
              data: (orders) {
                final filtered = orders.where((order) {
                  if (_statusFilter != null && order.status != _statusFilter) {
                    return false;
                  }
                  if (_searchQuery.isEmpty) return true;
                  return order.orderCode.toLowerCase().contains(_searchQuery) ||
                      order.customerName.toLowerCase().contains(_searchQuery) ||
                      order.technicianName.toLowerCase().contains(_searchQuery);
                }).toList();

                if (filtered.isEmpty) {
                  return const Center(
                    child: Padding(
                      padding: EdgeInsets.all(24),
                      child: Text(
                        'No work orders cached locally.\nCreate one offline or trigger Sync Now.',
                        textAlign: TextAlign.center,
                      ),
                    ),
                  );
                }

                return ListView.separated(
                  padding: const EdgeInsets.fromLTRB(16, 8, 16, 88),
                  itemCount: filtered.length,
                  separatorBuilder: (context, index) => const SizedBox(height: 10),
                  itemBuilder: (context, index) {
                    final order = filtered[index];
                    return _WorkOrderCard(
                      order: order,
                      onTap: () {
                        Navigator.of(context).push(
                          MaterialPageRoute<void>(
                            builder: (_) => OrderFormScreen(existing: order),
                          ),
                        );
                      },
                    );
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

class _ConnectivityBanner extends StatelessWidget {
  const _ConnectivityBanner({required this.isOnline});

  final bool isOnline;

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final bgColor =
        isOnline ? scheme.primaryContainer : scheme.errorContainer;
    final fgColor =
        isOnline ? scheme.onPrimaryContainer : scheme.onErrorContainer;

    return Container(
      width: double.infinity,
      color: bgColor,
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
      child: Row(
        children: [
          Icon(
            isOnline ? Icons.cloud_done_outlined : Icons.cloud_off_outlined,
            size: 18,
            color: fgColor,
          ),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              isOnline
                  ? 'Online — Local SQLite changes auto-sync with server'
                  : 'Offline Mode — Edits saved locally to outbox queue',
              style: Theme.of(context)
                  .textTheme
                  .labelMedium
                  ?.copyWith(color: fgColor),
            ),
          ),
        ],
      ),
    );
  }
}

class _WorkOrderCard extends StatelessWidget {
  const _WorkOrderCard({
    required this.order,
    required this.onTap,
  });

  final WorkOrderRecord order;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final checklist = order.checklist;
    final completedSteps = checklist.where((c) => c.completed).length;

    return Card(
      child: InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  Expanded(
                    child: Text(
                      '${order.orderCode} • ${order.customerName}',
                      style: Theme.of(context).textTheme.titleMedium,
                    ),
                  ),
                  _SyncBadgeChip(badge: order.syncBadge),
                ],
              ),
              const SizedBox(height: 6),
              Text(
                order.siteAddress,
                style: Theme.of(context).textTheme.bodyMedium,
              ),
              const SizedBox(height: 8),
              Wrap(
                spacing: 8,
                runSpacing: 6,
                children: [
                  Chip(
                    avatar: const Icon(Icons.engineering_outlined, size: 16),
                    label: Text(order.technicianName),
                    visualDensity: VisualDensity.compact,
                  ),
                  Chip(
                    label: Text(order.status.label),
                    visualDensity: VisualDensity.compact,
                  ),
                  Chip(
                    label: Text('Priority: ${order.priority.label}'),
                    visualDensity: VisualDensity.compact,
                  ),
                  Chip(
                    label: Text('v${order.version}'),
                    visualDensity: VisualDensity.compact,
                  ),
                  if (checklist.isNotEmpty)
                    Chip(
                      avatar: const Icon(Icons.checklist, size: 16),
                      label: Text('$completedSteps/${checklist.length}'),
                      visualDensity: VisualDensity.compact,
                    ),
                  if (order.latitude != null && order.longitude != null)
                    Chip(
                      avatar: const Icon(Icons.location_on_outlined, size: 16),
                      label: Text(
                        '${order.latitude!.toStringAsFixed(4)}, ${order.longitude!.toStringAsFixed(4)}',
                      ),
                      visualDensity: VisualDensity.compact,
                    ),
                ],
              ),
              if (order.lastConflictSummary != null) ...[
                const SizedBox(height: 8),
                Container(
                  width: double.infinity,
                  padding: const EdgeInsets.all(8),
                  decoration: BoxDecoration(
                    color: Theme.of(context).colorScheme.tertiaryContainer,
                    borderRadius: BorderRadius.circular(8),
                  ),
                  child: Text(
                    'Conflict reconciled: ${order.lastConflictSummary}',
                    style: Theme.of(context).textTheme.bodySmall?.copyWith(
                          color: Theme.of(context)
                              .colorScheme
                              .onTertiaryContainer,
                        ),
                  ),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

class _SyncBadgeChip extends StatelessWidget {
  const _SyncBadgeChip({required this.badge});

  final LocalSyncBadge badge;

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final (label, icon, bg, fg) = switch (badge) {
      LocalSyncBadge.synced => (
          'Synced',
          Icons.check_circle_outline,
          scheme.secondaryContainer,
          scheme.onSecondaryContainer,
        ),
      LocalSyncBadge.pending => (
          'Pending',
          Icons.schedule,
          scheme.primaryContainer,
          scheme.onPrimaryContainer,
        ),
      LocalSyncBadge.conflicted => (
          'Merged',
          Icons.merge_type,
          scheme.tertiaryContainer,
          scheme.onTertiaryContainer,
        ),
    };

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(16),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(icon, size: 14, color: fg),
          const SizedBox(width: 4),
          Text(
            label,
            style: Theme.of(context)
                .textTheme
                .labelSmall
                ?.copyWith(color: fg, fontWeight: FontWeight.w600),
          ),
        ],
      ),
    );
  }
}
