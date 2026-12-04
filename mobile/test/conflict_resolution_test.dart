import 'package:field_sync_mobile/core/sync/conflict_resolution_service.dart';
import 'package:flutter_test/flutter_test.dart';

class _FakeConflictApiGateway implements ConflictApiGateway {
  _FakeConflictApiGateway(this.items);

  final List<ConflictItem> items;
  final List<String> resolvedIds = <String>[];

  @override
  Future<List<ConflictItem>> fetchPendingConflicts() async {
    return items.where((item) => item.isPending).toList();
  }

  @override
  Future<ConflictItem> resolveConflict({
    required String conflictId,
    required ConflictResolutionChoice choice,
    required String resolvedBy,
    String? resolutionNotes,
  }) async {
    final index = items.indexWhere((item) => item.id == conflictId);
    if (index < 0) {
      throw StateError('Conflict not found: $conflictId');
    }

    final existing = items[index];
    final nextStatus = switch (choice) {
      ConflictResolutionChoice.keepServer =>
        ConflictRecordStatus.resolvedKeepServer,
      ConflictResolutionChoice.keepClient =>
        ConflictRecordStatus.resolvedKeepClient,
      ConflictResolutionChoice.mergeNotes =>
        ConflictRecordStatus.resolvedMerged,
    };

    final updated = ConflictItem(
      id: existing.id,
      workOrderId: existing.workOrderId,
      deviceId: existing.deviceId,
      clientPayloadJson: existing.clientPayloadJson,
      serverSnapshotJson: existing.serverSnapshotJson,
      conflictReason: existing.conflictReason,
      status: nextStatus,
      resolutionNotes: resolutionNotes,
      detectedAtUtc: existing.detectedAtUtc,
      resolvedAtUtc: DateTime.utc(2026, 12, 4, 15, 30, 0),
      resolvedBy: resolvedBy,
    );

    items[index] = updated;
    resolvedIds.add(conflictId);
    return updated;
  }
}

void main() {
  test('ConflictItem.fromJson parses payload maps and status cleanly', () {
    final item = ConflictItem.fromJson(<String, dynamic>{
      'id': '44444444-4444-4444-4444-444444444001',
      'workOrderId': '11111111-1111-1111-1111-111111111002',
      'deviceId': 'field-tablet-02',
      'clientPayloadJson': '{"status":"Completed","notes":"Offline note"}',
      'serverSnapshotJson': '{"status":"InProgress","notes":"Server note"}',
      'conflictReason': 'Version mismatch',
      'status': 'Pending',
      'detectedAtUtc': '2026-12-04T10:00:00Z',
    });

    expect(item.isPending, isTrue);
    expect(item.decodeClientPayload()['notes'], equals('Offline note'));
    expect(item.decodeServerSnapshot()['status'], equals('InProgress'));
  });

  test('mergeWorkOrderFields handles keepServer, keepClient, and mergeNotes',
      () {
    final service = ConflictResolutionService();
    const server = <String, dynamic>{
      'status': 'InProgress',
      'notes': 'Server inspection logged',
    };
    const client = <String, dynamic>{
      'status': 'Completed',
      'notes': 'Offline breaker test passed',
      'technicianName': 'Elena Rivera',
    };

    final keepServer = service.mergeWorkOrderFields(
      serverSnapshot: server,
      clientPayload: client,
      choice: ConflictResolutionChoice.keepServer,
    );
    expect(keepServer['status'], equals('InProgress'));
    expect(keepServer['notes'], equals('Server inspection logged'));

    final keepClient = service.mergeWorkOrderFields(
      serverSnapshot: server,
      clientPayload: client,
      choice: ConflictResolutionChoice.keepClient,
    );
    expect(keepClient['status'], equals('Completed'));
    expect(keepClient['notes'], equals('Offline breaker test passed'));

    final merged = service.mergeWorkOrderFields(
      serverSnapshot: server,
      clientPayload: client,
      choice: ConflictResolutionChoice.mergeNotes,
    );
    expect(merged['status'], equals('InProgress'));
    expect(merged['technicianName'], equals('Elena Rivera'));
    expect(
      merged['notes'],
      equals(
        'Server inspection logged\n[Offline Merge] Offline breaker test passed',
      ),
    );
  });

  test('computeSummary aggregates status counts and oldest pending age', () {
    final service = ConflictResolutionService();
    final nowUtc = DateTime.utc(2026, 12, 4, 12, 0, 0);

    final summary = service.computeSummary(
      <ConflictItem>[
        ConflictItem(
          id: 'c-1',
          workOrderId: 'wo-1',
          deviceId: 'tab-1',
          clientPayloadJson: '{}',
          serverSnapshotJson: '{}',
          conflictReason: 'Version mismatch',
          status: ConflictRecordStatus.pending,
          detectedAtUtc: DateTime.utc(2026, 12, 4, 11, 30, 0),
        ),
        ConflictItem(
          id: 'c-2',
          workOrderId: 'wo-2',
          deviceId: 'tab-2',
          clientPayloadJson: '{}',
          serverSnapshotJson: '{}',
          conflictReason: 'Concurrent edit',
          status: ConflictRecordStatus.resolvedMerged,
          detectedAtUtc: DateTime.utc(2026, 12, 4, 10, 0, 0),
          resolvedAtUtc: DateTime.utc(2026, 12, 4, 10, 20, 0),
          resolvedBy: 'ops@fieldsync.local',
        ),
      ],
      nowUtc: nowUtc,
    );

    expect(summary.totalCount, equals(2));
    expect(summary.pendingCount, equals(1));
    expect(summary.resolvedMergedCount, equals(1));
    expect(summary.oldestPendingAgeMinutes, equals(30.0));
  });

  test('loadPendingConflicts and resolveConflict update cached queue state',
      () async {
    final gateway = _FakeConflictApiGateway(<ConflictItem>[
      ConflictItem(
        id: 'c-100',
        workOrderId: 'wo-100',
        deviceId: 'tab-1',
        clientPayloadJson: '{"notes":"local"}',
        serverSnapshotJson: '{"notes":"server"}',
        conflictReason: 'Version mismatch',
        status: ConflictRecordStatus.pending,
        detectedAtUtc: DateTime.utc(2026, 12, 4, 14, 0, 0),
      ),
    ]);
    final service = ConflictResolutionService(gateway: gateway);

    final pending = await service.loadPendingConflicts();
    expect(pending, hasLength(1));

    await expectLater(
      () => service.resolveConflict(
        conflictId: 'c-100',
        choice: ConflictResolutionChoice.mergeNotes,
        resolvedBy: '   ',
      ),
      throwsArgumentError,
    );

    final resolved = await service.resolveConflict(
      conflictId: 'c-100',
      choice: ConflictResolutionChoice.mergeNotes,
      resolvedBy: 'tech.lead',
      resolutionNotes: 'Merged from unit test',
    );

    expect(resolved.status, equals(ConflictRecordStatus.resolvedMerged));
    expect(service.cachedPending, isEmpty);
    expect(gateway.resolvedIds, contains('c-100'));
  });
}
