import 'package:uuid/uuid.dart';

enum AttachmentUploadStatus {
  pending('pending'),
  uploaded('uploaded'),
  failed('failed');

  const AttachmentUploadStatus(this.dbValue);
  final String dbValue;

  static AttachmentUploadStatus fromDb(String value) {
    return AttachmentUploadStatus.values.firstWhere(
      (e) => e.dbValue == value,
      orElse: () => AttachmentUploadStatus.pending,
    );
  }
}

class LocalAttachmentRecord {
  const LocalAttachmentRecord({
    required this.clientAttachmentId,
    required this.workOrderId,
    required this.fileName,
    required this.contentType,
    required this.sizeBytes,
    required this.sha256Checksum,
    required this.storageUri,
    required this.status,
    required this.retryCount,
    this.lastError,
    required this.capturedAtUtc,
    this.uploadedAtUtc,
  });

  final String clientAttachmentId;
  final String workOrderId;
  final String fileName;
  final String contentType;
  final int sizeBytes;
  final String sha256Checksum;
  final String storageUri;
  final AttachmentUploadStatus status;
  final int retryCount;
  final String? lastError;
  final DateTime capturedAtUtc;
  final DateTime? uploadedAtUtc;
}

class DeviceHeartbeatPayload {
  const DeviceHeartbeatPayload({
    required this.deviceId,
    required this.platform,
    required this.appVersion,
    required this.pendingOutboxCount,
    required this.totalSyncedMutations,
    this.batteryPercent,
  });

  final String deviceId;
  final String platform;
  final String appVersion;
  final int pendingOutboxCount;
  final int totalSyncedMutations;
  final int? batteryPercent;

  Map<String, dynamic> toJson() => {
        'deviceId': deviceId,
        'platform': platform,
        'appVersion': appVersion,
        'pendingOutboxCount': pendingOutboxCount,
        'totalSyncedMutations': totalSyncedMutations,
        if (batteryPercent != null) 'batteryPercent': batteryPercent,
      };
}

class AttachmentRegistrationResult {
  const AttachmentRegistrationResult({
    required this.serverId,
    required this.clientAttachmentId,
    required this.created,
    required this.uploadedAtUtc,
  });

  final String serverId;
  final String clientAttachmentId;
  final bool created;
  final DateTime uploadedAtUtc;
}

class AttachmentSyncReport {
  const AttachmentSyncReport({
    required this.uploadedCount,
    required this.duplicateReconciledCount,
    required this.failedCount,
  });

  final int uploadedCount;
  final int duplicateReconciledCount;
  final int failedCount;
}

abstract interface class LocalAttachmentStore {
  Stream<List<LocalAttachmentRecord>> watchAttachmentsForOrder(
    String workOrderId,
  );
  Future<List<LocalAttachmentRecord>> listPendingAttachments();
  Future<void> upsertLocalAttachment(LocalAttachmentRecord record);
  Future<void> markAttachmentUploaded(
    String clientAttachmentId,
    DateTime uploadedAtUtc,
  );
  Future<void> markAttachmentFailed(
    String clientAttachmentId,
    int nextRetryCount,
    String errorMessage,
  );
}

abstract interface class AttachmentTelemetryGateway {
  Future<AttachmentRegistrationResult> registerAttachment({
    required LocalAttachmentRecord attachment,
    required String deviceId,
  });

  Future<void> sendDeviceHeartbeat(DeviceHeartbeatPayload payload);
}

class AttachmentOutboxService {
  AttachmentOutboxService({
    required LocalAttachmentStore store,
    required AttachmentTelemetryGateway gateway,
    required String deviceId,
    Uuid? uuid,
    DateTime Function()? clock,
  })  : _store = store,
        _gateway = gateway,
        _deviceId = deviceId,
        _uuid = uuid ?? const Uuid(),
        _clock = clock ?? (() => DateTime.now().toUtc());

  static final RegExp _sha256Pattern = RegExp(r'^[0-9a-fA-F]{64}$');

  final LocalAttachmentStore _store;
  final AttachmentTelemetryGateway _gateway;
  final String _deviceId;
  final Uuid _uuid;
  final DateTime Function() _clock;

  static bool isValidSha256Hex(String value) =>
      _sha256Pattern.hasMatch(value.trim());

  Future<LocalAttachmentRecord> queueOfflineAttachment({
    required String workOrderId,
    required String fileName,
    required String contentType,
    required int sizeBytes,
    required String sha256Checksum,
    required String storageUri,
    String? clientAttachmentId,
  }) async {
    final normalizedHash = sha256Checksum.trim().toLowerCase();
    if (!isValidSha256Hex(normalizedHash)) {
      throw ArgumentError.value(
        sha256Checksum,
        'sha256Checksum',
        'Attachment checksum must be a valid 64-character SHA-256 hex digest.',
      );
    }

    if (sizeBytes <= 0) {
      throw ArgumentError.value(
        sizeBytes,
        'sizeBytes',
        'Attachment size must be greater than zero.',
      );
    }

    final record = LocalAttachmentRecord(
      clientAttachmentId: clientAttachmentId ?? 'att-${_uuid.v4()}',
      workOrderId: workOrderId,
      fileName: fileName.trim(),
      contentType: contentType.trim(),
      sizeBytes: sizeBytes,
      sha256Checksum: normalizedHash,
      storageUri: storageUri.trim(),
      status: AttachmentUploadStatus.pending,
      retryCount: 0,
      capturedAtUtc: _clock(),
    );

    await _store.upsertLocalAttachment(record);
    return record;
  }

  Future<AttachmentSyncReport> flushPendingAttachments() async {
    final pending = await _store.listPendingAttachments();
    var uploaded = 0;
    var duplicates = 0;
    var failed = 0;

    for (final item in pending) {
      try {
        final result = await _gateway.registerAttachment(
          attachment: item,
          deviceId: _deviceId,
        );
        await _store.markAttachmentUploaded(
          item.clientAttachmentId,
          result.uploadedAtUtc,
        );
        if (result.created) {
          uploaded++;
        } else {
          duplicates++;
        }
      } catch (err) {
        failed++;
        await _store.markAttachmentFailed(
          item.clientAttachmentId,
          item.retryCount + 1,
          err.toString(),
        );
      }
    }

    return AttachmentSyncReport(
      uploadedCount: uploaded,
      duplicateReconciledCount: duplicates,
      failedCount: failed,
    );
  }

  Future<void> reportDeviceHeartbeat({
    required String platform,
    required String appVersion,
    required int pendingOutboxCount,
    required int totalSyncedMutations,
    int? batteryPercent,
  }) {
    final clampedBattery = batteryPercent?.clamp(0, 100);
    return _gateway.sendDeviceHeartbeat(
      DeviceHeartbeatPayload(
        deviceId: _deviceId,
        platform: platform,
        appVersion: appVersion,
        pendingOutboxCount: pendingOutboxCount < 0 ? 0 : pendingOutboxCount,
        totalSyncedMutations:
            totalSyncedMutations < 0 ? 0 : totalSyncedMutations,
        batteryPercent: clampedBattery,
      ),
    );
  }
}
