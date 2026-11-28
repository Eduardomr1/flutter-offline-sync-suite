import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'features/orders/presentation/orders_list_screen.dart';
import 'features/orders/providers/orders_providers.dart';
import 'features/sync_queue/presentation/sync_queue_screen.dart';

class FieldSyncApp extends StatelessWidget {
  const FieldSyncApp({super.key});

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'FieldSync Offline Suite',
      debugShowCheckedModeBanner: false,
      theme: ThemeData(
        useMaterial3: true,
        colorSchemeSeed: const Color(0xFF0D6EFD),
      ),
      home: const _HomeShell(),
    );
  }
}

class _HomeShell extends ConsumerStatefulWidget {
  const _HomeShell();

  @override
  ConsumerState<_HomeShell> createState() => _HomeShellState();
}

class _HomeShellState extends ConsumerState<_HomeShell> {
  int _selectedIndex = 0;

  @override
  Widget build(BuildContext context) {
    final pendingCount = ref.watch(outboxEntriesProvider).maybeWhen(
          data: (entries) => entries.length,
          orElse: () => 0,
        );

    return Scaffold(
      body: IndexedStack(
        index: _selectedIndex,
        children: const [
          OrdersListScreen(),
          SyncQueueScreen(),
        ],
      ),
      bottomNavigationBar: NavigationBar(
        selectedIndex: _selectedIndex,
        onDestinationSelected: (index) =>
            setState(() => _selectedIndex = index),
        destinations: [
          const NavigationDestination(
            icon: Icon(Icons.assignment_outlined),
            selectedIcon: Icon(Icons.assignment),
            label: 'Work Orders',
          ),
          NavigationDestination(
            icon: Badge(
              isLabelVisible: pendingCount > 0,
              label: Text('$pendingCount'),
              child: const Icon(Icons.sync_alt_outlined),
            ),
            selectedIcon: Badge(
              isLabelVisible: pendingCount > 0,
              label: Text('$pendingCount'),
              child: const Icon(Icons.sync_alt),
            ),
            label: 'Sync Outbox',
          ),
        ],
      ),
    );
  }
}
