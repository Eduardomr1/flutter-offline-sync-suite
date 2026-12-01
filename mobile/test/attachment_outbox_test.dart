import 'package:field_sync_mobile/core/sync/attachment_outbox_service.dart';
import 'package:flutter_test/flutter_test.dart';

class _InMemoryAttachmentStore implements LocalAttachmentStore {
  final Map<String, LocalAttachmentRecord> _records = {};

  @override
  Stream<List<LocalAttachmentRecord>> watchAttachmentsForOrder(
    String workOrderId,
  ) {
    return Stream.value(
      _records.values.where((r) => r.workOrderId == workOrderId).toList(),
    );
  }

  @override
  Future<List<LocalAttachmentRecord>> listPendingAttachments() async {
    return _records.values
        .where((r) => r.status != AttachmentUploadStatus.uploaded)
        .toList();
  }

  @override
  Future<void> upsertLocalAttachment(LocalAttachmentRecord record) async {
    _records[record.clientAttachmentId] = record;
  }

  @override
  Future<void> markAttachmentUploaded(
    String clientAttachmentId,
    DateTime uploadedAtUtc,
  ) async {
    final existing = _records[clientAttachmentId];
    if (existing == null) return;
    _records[clientAttachmentId] = LocalAttachmentRecord(
      clientAttachmentId: existing.clientAttachmentId,
      workOrderId: existing.workOrderId,
      fileName: existing.fileName,
      contentType: existing.contentType,
      sizeBytes: existing.sizeBytes,
      sha256Checksum: existing.sha256Checksum,
      storageUri: existing.storageUri,
      status: AttachmentUploadStatus.uploaded,
      retryCount: existing.retryCount,
      capturedAtUtc: existing.capturedAtUtc,
      uploadedAtUtc: uploadedAtUtc,
    );
  }

  @override
  Future<void> markAttachmentFailed(
    String clientAttachmentId,
    int nextRetryCount,
    String errorMessage,
  ) async {
    final existing = _records[clientAttachmentId];
    if (existing == null) return;
    _records[clientAttachmentId] = LocalAttachmentRecord(
      clientAttachmentId: existing.clientAttachmentId,
      workOrderId: existing.workOrderId,
      fileName: existing.fileName,
      contentType: existing.contentType,
      sizeBytes: existing.sizeBytes,
      sha256Checksum: existing.sha256Checksum,
      storageUri: existing.storageUri,
      status: AttachmentUploadStatus.failed,
      retryCount: nextRetryCount,
      lastError: errorMessage,
      capturedAtUtc: existing.capturedAtUtc,
    );
  }
}

class _FakeAttachmentGateway implements AttachmentTelemetryGateway {
  final Set<String> registeredIds = {};
  final List<DeviceHeartbeatPayload> heartbeats = [];
  bool failNextUpload = false;

  @override
  Future<AttachmentRegistrationResult> registerAttachment({
    required LocalAttachmentRecord attachment,
    required String deviceId,
  }) async {
    if (failNextUpload) {
      failNextUpload = false;
      throw StateError('Simulated offline transport drop');
    }

    final created = registeredIds.add(attachment.clientAttachmentId);
    return AttachmentRegistrationResult(
      serverId: 'srv-${attachment.clientAttachmentId}',
      clientAttachmentId: attachment.clientAttachmentId,
      created: created,
      uploadedAtUtc: DateTime.utc(2026, 12, 1, 14, 0, 0),
    );
  }

  @override
  Future<void> sendDeviceHeartbeat(DeviceHeartbeatPayload payload) async {
    heartbeats.add(payload);
  }
}

void main() {
  const validSha256 =
      'a3f5c8e21b9d4076f123456789abcdef0123456789abcdef0123456789abcdef';

  test('validates SHA-256 hex digest before queueing offline attachment', () async {
    final store = _InMemoryAttachmentStore();
    final gateway = _FakeAttachmentGateway();
    final service = AttachmentOutboxService(
      store: store,
      gateway: gateway,
      deviceId: 'android-field-01',
    );

    await expectLater(
      () => service.queueOfflineAttachment(
        workOrderId: '11111111-1111-1111-1111-111111111111',
        fileName: 'panel.jpg',
        contentType: 'image/jpeg',
        sizeBytes: 245000,
        sha256Checksum: 'not-a-valid-sha256',
        storageUri: 'file:///local/panel.jpg',
      ),
      throwsArgumentError,
    );
  });

  test('queues attachment offline, retries after failure, and reconciles duplicates idempotently', () async {
    final store = _InMemoryAttachmentStore();
    final gateway = _FakeAttachmentGateway()..failNextUpload = true;
    final service = AttachmentOutboxService(
      store: store,
      gateway: gateway,
      deviceId: 'android-field-01',
    );

    final queued = await service.queueOfflineAttachment(
      workOrderId: '11111111-1111-1111-1111-111111111111',
      fileName: 'transformer_photo.jpg',
      contentType: 'image/jpeg',
      sizeBytes: 420128,
      sha256Checksum: validSha256.toUpperCase(),
      storageUri: 's3://fieldsync/transformer_photo.jpg',
      clientAttachmentId: 'att-fixed-01',
    );

    expect(queued.sha256Checksum, equals(validSha256));

    // First flush fails -> marked failed with retryCount 1
    final first = await service.flushPendingAttachments();
    expect(first.failedCount, equals(1));
    expect(first.uploadedCount, equals(0));

    // Second flush succeeds -> uploaded cleanly
    final second = await service.flushPendingAttachments();
    expect(second.uploadedCount, equals(1));
    expect(second.failedCount, equals(0));

    // Re-queueing same ClientAttachmentId reconciles as duplicate without duplicating on server
    await service.queueOfflineAttachment(
      workOrderId: '11111111-1111-1111-1111-111111111111',
      fileName: 'transformer_photo.jpg',
      contentType: 'image/jpeg',
      sizeBytes: 420128,
      sha256Checksum: validSha256,
      storageUri: 's3://fieldsync/transformer_photo.jpg',
      clientAttachmentId: 'att-fixed-01',
    );
    final third = await service.flushPendingAttachments();
    expect(third.duplicateReconciledCount, equals(1));
    expect(gateway.registeredIds.length, equals(1));
  });

  test('reports clamped device telemetry heartbeat payload', () async {
    final store = _InMemoryAttachmentStore();
    final gateway = _FakeAttachmentGateway();
    final service = AttachmentOutboxService(
      store: store,
      gateway: gateway,
      deviceId: 'ios-tech-09',
    );

    await service.reportDeviceHeartbeat(
      platform: 'iOS',
      appVersion: '1.1.0',
      pendingOutboxCount: 3,
      totalSyncedMutations: 42,
      batteryPercent: 120,
    );

    expect(gateway.heartbeats, hasLength(1));
    final json = gateway.heartbeats.single.toJson();
    expect(json['deviceId'], equals('ios-tech-09'));
    expect(json['batteryPercent'], equals(100));
    expect(json['pendingOutboxCount'], equals(3));
  });
}
