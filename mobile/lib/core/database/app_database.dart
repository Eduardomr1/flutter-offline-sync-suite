import 'dart:convert';
import 'dart:io';

import 'package:drift/drift.dart';
import 'package:drift/native.dart';
import 'package:path/path.dart' as p;
import 'package:path_provider/path_provider.dart';

import '../sync/attachment_outbox_service.dart';
import '../sync/local_sync_store.dart';
import '../sync/sync_models.dart';

part 'app_database.g.dart';

@DataClassName('LocalFieldOrder')
class LocalFieldOrders extends Table {
  TextColumn get id => text()();
  TextColumn get orderCode => text()();
  TextColumn get customerName => text()();
  TextColumn get siteAddress => text()();
  TextColumn get technicianName => text()();
  TextColumn get status => text().withDefault(const Constant('Assigned'))();
  TextColumn get priority => text().withDefault(const Constant('Medium'))();
  TextColumn get notes => text().withDefault(const Constant(''))();
  TextColumn get checklistJson => text().withDefault(const Constant('[]'))();
  RealColumn get latitude => real().nullable()();
  RealColumn get longitude => real().nullable()();
  IntColumn get version => integer().withDefault(const Constant(0))();
  TextColumn get syncState => text().withDefault(const Constant('synced'))();
  TextColumn get lastConflictSummary => text().nullable()();
  DateTimeColumn get updatedAtUtc => dateTime()();
  DateTimeColumn get deletedAtUtc => dateTime().nullable()();

  @override
  Set<Column<Object>> get primaryKey => {id};
}

@DataClassName('SyncOutboxEntry')
class SyncOutboxEntries extends Table {
  IntColumn get id => integer().autoIncrement()();
  TextColumn get clientMutationId => text().unique()();
  TextColumn get entityId => text()();
  TextColumn get operation => text()();
  IntColumn get baseVersion => integer()();
  TextColumn get payloadJson => text()();
  TextColumn get conflictStrategy =>
      text().withDefault(const Constant('MergeNotes'))();
  TextColumn get status => text().withDefault(const Constant('pending'))();
  IntColumn get retryCount => integer().withDefault(const Constant(0))();
  TextColumn get lastError => text().nullable()();
  DateTimeColumn get nextRetryAtUtc => dateTime().nullable()();
  DateTimeColumn get createdAtUtc => dateTime()();
  DateTimeColumn get updatedAtUtc => dateTime()();
}

@DataClassName('SyncCursor')
class SyncCursors extends Table {
  TextColumn get key => text()();
  TextColumn get value => text()();

  @override
  Set<Column<Object>> get primaryKey => {key};
}

@DataClassName('LocalOrderAttachment')
class LocalOrderAttachments extends Table {
  TextColumn get clientAttachmentId => text()();
  TextColumn get workOrderId => text()();
  TextColumn get fileName => text()();
  TextColumn get contentType => text()();
  IntColumn get sizeBytes => integer()();
  TextColumn get sha256Checksum => text()();
  TextColumn get storageUri => text()();
  TextColumn get status => text().withDefault(const Constant('pending'))();
  IntColumn get retryCount => integer().withDefault(const Constant(0))();
  TextColumn get lastError => text().nullable()();
  DateTimeColumn get capturedAtUtc => dateTime()();
  DateTimeColumn get uploadedAtUtc => dateTime().nullable()();

  @override
  Set<Column<Object>> get primaryKey => {clientAttachmentId};
}

LazyDatabase _openConnection() {
  return LazyDatabase(() async {
    final dbFolder = await getApplicationDocumentsDirectory();
    final file = File(p.join(dbFolder.path, 'fieldsync_local.sqlite'));
    return NativeDatabase.createInBackground(file);
  });
}

@DriftDatabase(
  tables: [
    LocalFieldOrders,
    SyncOutboxEntries,
    SyncCursors,
    LocalOrderAttachments,
  ],
)
class AppDatabase extends _$AppDatabase
    implements LocalSyncStore, LocalAttachmentStore {
  AppDatabase([QueryExecutor? executor]) : super(executor ?? _openConnection());

  AppDatabase.inMemory() : super(NativeDatabase.memory());

  static const String _pullCursorKey = 'last_pull_cursor_utc';

  @override
  int get schemaVersion => 2;

  @override
  Stream<List<WorkOrderRecord>> watchActiveOrders() {
    final query = select(localFieldOrders)
      ..where((t) => t.deletedAtUtc.isNull())
      ..orderBy([(t) => OrderingTerm.desc(t.updatedAtUtc)]);
    return query.watch().map((rows) => rows.map(_mapOrder).toList());
  }

  @override
  Future<List<WorkOrderRecord>> listActiveOrders() async {
    final query = select(localFieldOrders)
      ..where((t) => t.deletedAtUtc.isNull())
      ..orderBy([(t) => OrderingTerm.desc(t.updatedAtUtc)]);
    final rows = await query.get();
    return rows.map(_mapOrder).toList();
  }

  @override
  Future<WorkOrderRecord?> getOrderById(String id) async {
    final row = await (select(localFieldOrders)
          ..where((t) => t.id.equals(id)))
        .getSingleOrNull();
    return row == null ? null : _mapOrder(row);
  }

  @override
  Future<String> upsertOrderAndEnqueueMutation({
    required WorkOrderRecord order,
    required SyncOperationType operation,
    required int baseVersion,
    required String clientMutationId,
    required ConflictResolutionStrategy conflictStrategy,
    required DateTime nowUtc,
  }) async {
    final utcNow = nowUtc.toUtc();
    final payload = jsonEncode({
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
    });

    await transaction(() async {
      await into(localFieldOrders).insertOnConflictUpdate(
        LocalFieldOrdersCompanion(
          id: Value(order.id),
          orderCode: Value(order.orderCode),
          customerName: Value(order.customerName),
          siteAddress: Value(order.siteAddress),
          technicianName: Value(order.technicianName),
          status: Value(order.status.apiValue),
          priority: Value(order.priority.apiValue),
          notes: Value(order.notes),
          checklistJson: Value(order.checklistJson),
          latitude: Value(order.latitude),
          longitude: Value(order.longitude),
          version: Value(baseVersion),
          syncState: Value(LocalSyncBadge.pending.dbValue),
          lastConflictSummary: const Value(null),
          updatedAtUtc: Value(utcNow),
          deletedAtUtc: const Value(null),
        ),
      );

      await into(syncOutboxEntries).insert(
        SyncOutboxEntriesCompanion(
          clientMutationId: Value(clientMutationId),
          entityId: Value(order.id),
          operation: Value(operation.apiValue),
          baseVersion: Value(baseVersion),
          payloadJson: Value(payload),
          conflictStrategy: Value(conflictStrategy.apiValue),
          status: Value(OutboxEntryStatus.pending.dbValue),
          retryCount: const Value(0),
          lastError: const Value(null),
          nextRetryAtUtc: const Value(null),
          createdAtUtc: Value(utcNow),
          updatedAtUtc: Value(utcNow),
        ),
      );
    });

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
    final utcNow = nowUtc.toUtc();
    await transaction(() async {
      await (update(localFieldOrders)..where((t) => t.id.equals(orderId)))
          .write(
        LocalFieldOrdersCompanion(
          deletedAtUtc: Value(utcNow),
          updatedAtUtc: Value(utcNow),
          syncState: Value(LocalSyncBadge.pending.dbValue),
        ),
      );

      await into(syncOutboxEntries).insert(
        SyncOutboxEntriesCompanion(
          clientMutationId: Value(clientMutationId),
          entityId: Value(orderId),
          operation: Value(SyncOperationType.delete.apiValue),
          baseVersion: Value(baseVersion),
          payloadJson: const Value('{}'),
          conflictStrategy: Value(conflictStrategy.apiValue),
          status: Value(OutboxEntryStatus.pending.dbValue),
          retryCount: const Value(0),
          lastError: const Value(null),
          nextRetryAtUtc: const Value(null),
          createdAtUtc: Value(utcNow),
          updatedAtUtc: Value(utcNow),
        ),
      );
    });

    return clientMutationId;
  }

  @override
  Stream<List<OutboxMutationRecord>> watchOutboxEntries() {
    final query = select(syncOutboxEntries)
      ..orderBy([(t) => OrderingTerm.asc(t.id)]);
    return query.watch().map((rows) => rows.map(_mapOutbox).toList());
  }

  @override
  Future<List<OutboxMutationRecord>> getDueOutboxEntries(
    DateTime nowUtc, {
    bool includeAllFailed = false,
  }) async {
    final utcNow = nowUtc.toUtc();
    final query = select(syncOutboxEntries)
      ..where((t) {
        final eligibleStatus = t.status.isIn(const ['pending', 'failed']);
        if (includeAllFailed) {
          return eligibleStatus;
        }
        return eligibleStatus &
            (t.nextRetryAtUtc.isNull() |
                t.nextRetryAtUtc.isSmallerOrEqualValue(utcNow));
      })
      ..orderBy([(t) => OrderingTerm.asc(t.id)]);

    final rows = await query.get();
    return rows.map(_mapOutbox).toList();
  }

  @override
  Future<void> markOutboxSyncing(
    List<String> clientMutationIds,
    DateTime nowUtc,
  ) async {
    if (clientMutationIds.isEmpty) return;
    await (update(syncOutboxEntries)
          ..where((t) => t.clientMutationId.isIn(clientMutationIds)))
        .write(
      SyncOutboxEntriesCompanion(
        status: Value(OutboxEntryStatus.syncing.dbValue),
        updatedAtUtc: Value(nowUtc.toUtc()),
      ),
    );
  }

  @override
  Future<void> removeOutboxEntry(String clientMutationId) async {
    await (delete(syncOutboxEntries)
          ..where((t) => t.clientMutationId.equals(clientMutationId)))
        .go();
  }

  @override
  Future<void> markOutboxFailed({
    required String clientMutationId,
    required int nextRetryCount,
    required DateTime nextRetryAtUtc,
    required String errorMessage,
    required DateTime nowUtc,
  }) async {
    await (update(syncOutboxEntries)
          ..where((t) => t.clientMutationId.equals(clientMutationId)))
        .write(
      SyncOutboxEntriesCompanion(
        status: Value(OutboxEntryStatus.failed.dbValue),
        retryCount: Value(nextRetryCount),
        nextRetryAtUtc: Value(nextRetryAtUtc.toUtc()),
        lastError: Value(errorMessage),
        updatedAtUtc: Value(nowUtc.toUtc()),
      ),
    );
  }

  @override
  Future<void> markOutboxConflicted({
    required String clientMutationId,
    required String summary,
    required DateTime nowUtc,
  }) async {
    await (update(syncOutboxEntries)
          ..where((t) => t.clientMutationId.equals(clientMutationId)))
        .write(
      SyncOutboxEntriesCompanion(
        status: Value(OutboxEntryStatus.conflicted.dbValue),
        lastError: Value(summary),
        updatedAtUtc: Value(nowUtc.toUtc()),
      ),
    );
  }

  @override
  Future<void> resetFailedOutboxEntries(DateTime nowUtc) async {
    await (update(syncOutboxEntries)
          ..where((t) => t.status.isIn(const ['failed', 'syncing'])))
        .write(
      SyncOutboxEntriesCompanion(
        status: Value(OutboxEntryStatus.pending.dbValue),
        nextRetryAtUtc: const Value(null),
        updatedAtUtc: Value(nowUtc.toUtc()),
      ),
    );
  }

  @override
  Future<void> applyAuthoritativeServerOrder(
    WorkOrderRecord serverOrder, {
    LocalSyncBadge badge = LocalSyncBadge.synced,
    String? conflictSummary,
  }) async {
    await into(localFieldOrders).insertOnConflictUpdate(
      LocalFieldOrdersCompanion(
        id: Value(serverOrder.id),
        orderCode: Value(serverOrder.orderCode),
        customerName: Value(serverOrder.customerName),
        siteAddress: Value(serverOrder.siteAddress),
        technicianName: Value(serverOrder.technicianName),
        status: Value(serverOrder.status.apiValue),
        priority: Value(serverOrder.priority.apiValue),
        notes: Value(serverOrder.notes),
        checklistJson: Value(serverOrder.checklistJson),
        latitude: Value(serverOrder.latitude),
        longitude: Value(serverOrder.longitude),
        version: Value(serverOrder.version),
        syncState: Value(badge.dbValue),
        lastConflictSummary: Value(conflictSummary),
        updatedAtUtc: Value(serverOrder.updatedAtUtc.toUtc()),
        deletedAtUtc: Value(serverOrder.deletedAtUtc?.toUtc()),
      ),
    );
  }

  @override
  Future<DateTime?> getLastPullCursorUtc() async {
    final row = await (select(syncCursors)
          ..where((t) => t.key.equals(_pullCursorKey)))
        .getSingleOrNull();
    if (row == null) return null;
    return DateTime.tryParse(row.value)?.toUtc();
  }

  @override
  Future<void> setLastPullCursorUtc(DateTime cursorUtc) async {
    await into(syncCursors).insertOnConflictUpdate(
      SyncCursorsCompanion(
        key: const Value(_pullCursorKey),
        value: Value(cursorUtc.toUtc().toIso8601String()),
      ),
    );
  }

  @override
  Stream<List<LocalAttachmentRecord>> watchAttachmentsForOrder(
    String workOrderId,
  ) {
    final query = select(localOrderAttachments)
      ..where((t) => t.workOrderId.equals(workOrderId))
      ..orderBy([(t) => OrderingTerm.desc(t.capturedAtUtc)]);
    return query.watch().map((rows) => rows.map(_mapAttachment).toList());
  }

  @override
  Future<List<LocalAttachmentRecord>> listPendingAttachments() async {
    final query = select(localOrderAttachments)
      ..where((t) => t.status.isIn(const ['pending', 'failed']))
      ..orderBy([(t) => OrderingTerm.asc(t.capturedAtUtc)]);
    final rows = await query.get();
    return rows.map(_mapAttachment).toList();
  }

  @override
  Future<void> upsertLocalAttachment(LocalAttachmentRecord record) async {
    await into(localOrderAttachments).insertOnConflictUpdate(
      LocalOrderAttachmentsCompanion(
        clientAttachmentId: Value(record.clientAttachmentId),
        workOrderId: Value(record.workOrderId),
        fileName: Value(record.fileName),
        contentType: Value(record.contentType),
        sizeBytes: Value(record.sizeBytes),
        sha256Checksum: Value(record.sha256Checksum),
        storageUri: Value(record.storageUri),
        status: Value(record.status.dbValue),
        retryCount: Value(record.retryCount),
        lastError: Value(record.lastError),
        capturedAtUtc: Value(record.capturedAtUtc.toUtc()),
        uploadedAtUtc: Value(record.uploadedAtUtc?.toUtc()),
      ),
    );
  }

  @override
  Future<void> markAttachmentUploaded(
    String clientAttachmentId,
    DateTime uploadedAtUtc,
  ) async {
    await (update(localOrderAttachments)
          ..where((t) => t.clientAttachmentId.equals(clientAttachmentId)))
        .write(
      LocalOrderAttachmentsCompanion(
        status: Value(AttachmentUploadStatus.uploaded.dbValue),
        lastError: const Value(null),
        uploadedAtUtc: Value(uploadedAtUtc.toUtc()),
      ),
    );
  }

  @override
  Future<void> markAttachmentFailed(
    String clientAttachmentId,
    int nextRetryCount,
    String errorMessage,
  ) async {
    await (update(localOrderAttachments)
          ..where((t) => t.clientAttachmentId.equals(clientAttachmentId)))
        .write(
      LocalOrderAttachmentsCompanion(
        status: Value(AttachmentUploadStatus.failed.dbValue),
        retryCount: Value(nextRetryCount),
        lastError: Value(errorMessage),
      ),
    );
  }

  LocalAttachmentRecord _mapAttachment(LocalOrderAttachment row) {
    return LocalAttachmentRecord(
      clientAttachmentId: row.clientAttachmentId,
      workOrderId: row.workOrderId,
      fileName: row.fileName,
      contentType: row.contentType,
      sizeBytes: row.sizeBytes,
      sha256Checksum: row.sha256Checksum,
      storageUri: row.storageUri,
      status: AttachmentUploadStatus.fromDb(row.status),
      retryCount: row.retryCount,
      lastError: row.lastError,
      capturedAtUtc: row.capturedAtUtc.toUtc(),
      uploadedAtUtc: row.uploadedAtUtc?.toUtc(),
    );
  }

  WorkOrderRecord _mapOrder(LocalFieldOrder row) {
    return WorkOrderRecord(
      id: row.id,
      orderCode: row.orderCode,
      customerName: row.customerName,
      siteAddress: row.siteAddress,
      technicianName: row.technicianName,
      status: WorkOrderStatus.fromApi(row.status),
      priority: WorkOrderPriority.fromApi(row.priority),
      notes: row.notes,
      checklistJson: row.checklistJson,
      latitude: row.latitude,
      longitude: row.longitude,
      version: row.version,
      syncBadge: LocalSyncBadge.fromDb(row.syncState),
      lastConflictSummary: row.lastConflictSummary,
      updatedAtUtc: row.updatedAtUtc.toUtc(),
      deletedAtUtc: row.deletedAtUtc?.toUtc(),
    );
  }

  OutboxMutationRecord _mapOutbox(SyncOutboxEntry row) {
    return OutboxMutationRecord(
      id: row.id,
      clientMutationId: row.clientMutationId,
      entityId: row.entityId,
      operation: SyncOperationType.fromApi(row.operation),
      baseVersion: row.baseVersion,
      payloadJson: row.payloadJson,
      conflictStrategy: ConflictResolutionStrategy.fromApi(
        row.conflictStrategy,
      ),
      status: OutboxEntryStatus.fromDb(row.status),
      retryCount: row.retryCount,
      lastError: row.lastError,
      nextRetryAtUtc: row.nextRetryAtUtc?.toUtc(),
      createdAtUtc: row.createdAtUtc.toUtc(),
      updatedAtUtc: row.updatedAtUtc.toUtc(),
    );
  }
}
