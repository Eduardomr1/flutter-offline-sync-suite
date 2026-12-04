import 'dart:convert';

import 'package:http/http.dart' as http;

import '../sync/attachment_outbox_service.dart';
import '../sync/conflict_resolution_service.dart';
import '../sync/sync_models.dart';

class SyncApiException implements Exception {
  const SyncApiException({
    required this.statusCode,
    required this.message,
  });

  final int statusCode;
  final String message;

  bool get isTransient => statusCode >= 500 || statusCode == 408 || statusCode == 429;

  @override
  String toString() => 'SyncApiException($statusCode): $message';
}

class SyncConflictApiDetail {
  const SyncConflictApiDetail({
    required this.strategy,
    required this.clientBaseVersion,
    required this.previousServerVersion,
    required this.resolvedServerVersion,
    required this.summary,
  });

  final ConflictResolutionStrategy strategy;
  final int clientBaseVersion;
  final int previousServerVersion;
  final int resolvedServerVersion;
  final String summary;

  factory SyncConflictApiDetail.fromJson(Map<String, dynamic> json) {
    return SyncConflictApiDetail(
      strategy: ConflictResolutionStrategy.fromApi(
        (json['strategy'] ?? 'ServerWins').toString(),
      ),
      clientBaseVersion: (json['clientBaseVersion'] as num?)?.toInt() ?? 0,
      previousServerVersion:
          (json['previousServerVersion'] as num?)?.toInt() ?? 0,
      resolvedServerVersion:
          (json['resolvedServerVersion'] as num?)?.toInt() ?? 0,
      summary: (json['summary'] ?? '').toString(),
    );
  }
}

class SyncMutationApiResult {
  const SyncMutationApiResult({
    required this.clientMutationId,
    required this.entityId,
    required this.operation,
    required this.outcome,
    required this.serverVersion,
    this.serverState,
    this.conflict,
  });

  final String clientMutationId;
  final String entityId;
  final SyncOperationType operation;
  final String outcome;
  final int serverVersion;
  final WorkOrderRecord? serverState;
  final SyncConflictApiDetail? conflict;

  bool get isApplied => outcome.toLowerCase() == 'applied';
  bool get isDuplicateIgnored => outcome.toLowerCase() == 'duplicateignored';
  bool get isConflictResolved => outcome.toLowerCase() == 'conflictresolved';

  factory SyncMutationApiResult.fromJson(Map<String, dynamic> json) {
    final serverStateRaw = json['serverState'];
    final conflictRaw = json['conflict'];
    return SyncMutationApiResult(
      clientMutationId: (json['clientMutationId'] ?? '').toString(),
      entityId: (json['entityId'] ?? '').toString(),
      operation: SyncOperationType.fromApi(
        (json['operation'] ?? 'Update').toString(),
      ),
      outcome: (json['outcome'] ?? 'Applied').toString(),
      serverVersion: (json['serverVersion'] as num?)?.toInt() ?? 0,
      serverState: serverStateRaw is Map<String, dynamic>
          ? workOrderFromApiJson(serverStateRaw)
          : null,
      conflict: conflictRaw is Map<String, dynamic>
          ? SyncConflictApiDetail.fromJson(conflictRaw)
          : null,
    );
  }
}

class SyncPushApiResponse {
  const SyncPushApiResponse({
    required this.deviceId,
    required this.serverTimestampUtc,
    required this.appliedCount,
    required this.duplicateIgnoredCount,
    required this.conflictResolvedCount,
    required this.results,
  });

  final String deviceId;
  final DateTime serverTimestampUtc;
  final int appliedCount;
  final int duplicateIgnoredCount;
  final int conflictResolvedCount;
  final List<SyncMutationApiResult> results;

  factory SyncPushApiResponse.fromJson(Map<String, dynamic> json) {
    final rawResults = (json['results'] as List<dynamic>? ?? const [])
        .whereType<Map<String, dynamic>>()
        .map(SyncMutationApiResult.fromJson)
        .toList();

    return SyncPushApiResponse(
      deviceId: (json['deviceId'] ?? '').toString(),
      serverTimestampUtc: DateTime.parse(
        (json['serverTimestampUtc'] ?? DateTime.now().toUtc().toIso8601String())
            .toString(),
      ).toUtc(),
      appliedCount: (json['appliedCount'] as num?)?.toInt() ?? 0,
      duplicateIgnoredCount:
          (json['duplicateIgnoredCount'] as num?)?.toInt() ?? 0,
      conflictResolvedCount:
          (json['conflictResolvedCount'] as num?)?.toInt() ?? 0,
      results: rawResults,
    );
  }
}

class SyncPullApiResponse {
  const SyncPullApiResponse({
    required this.serverTimestampUtc,
    this.sinceUtc,
    required this.hasMore,
    required this.changes,
  });

  final DateTime serverTimestampUtc;
  final DateTime? sinceUtc;
  final bool hasMore;
  final List<WorkOrderRecord> changes;

  factory SyncPullApiResponse.fromJson(Map<String, dynamic> json) {
    final rawChanges = (json['changes'] as List<dynamic>? ?? const [])
        .whereType<Map<String, dynamic>>()
        .map(workOrderFromApiJson)
        .toList();

    return SyncPullApiResponse(
      serverTimestampUtc: DateTime.parse(
        (json['serverTimestampUtc'] ?? DateTime.now().toUtc().toIso8601String())
            .toString(),
      ).toUtc(),
      sinceUtc: json['sinceUtc'] != null
          ? DateTime.tryParse(json['sinceUtc'].toString())?.toUtc()
          : null,
      hasMore: json['hasMore'] == true,
      changes: rawChanges,
    );
  }
}

WorkOrderRecord workOrderFromApiJson(Map<String, dynamic> json) {
  return WorkOrderRecord(
    id: (json['id'] ?? '').toString(),
    orderCode: (json['orderCode'] ?? '').toString(),
    customerName: (json['customerName'] ?? '').toString(),
    siteAddress: (json['siteAddress'] ?? '').toString(),
    technicianName: (json['technicianName'] ?? '').toString(),
    status: WorkOrderStatus.fromApi((json['status'] ?? 'Assigned').toString()),
    priority:
        WorkOrderPriority.fromApi((json['priority'] ?? 'Medium').toString()),
    notes: (json['notes'] ?? '').toString(),
    checklistJson: (json['checklistJson'] ?? '[]').toString(),
    latitude: (json['latitude'] as num?)?.toDouble(),
    longitude: (json['longitude'] as num?)?.toDouble(),
    version: (json['version'] as num?)?.toInt() ?? 1,
    syncBadge: LocalSyncBadge.synced,
    updatedAtUtc: DateTime.parse(
      (json['updatedAtUtc'] ?? DateTime.now().toUtc().toIso8601String())
          .toString(),
    ).toUtc(),
    deletedAtUtc: json['deletedAtUtc'] != null
        ? DateTime.tryParse(json['deletedAtUtc'].toString())?.toUtc()
        : null,
  );
}

abstract interface class SyncApiGateway {
  Future<SyncPushApiResponse> pushMutations({
    required String deviceId,
    required List<OutboxMutationRecord> mutations,
    ConflictResolutionStrategy defaultStrategy =
        ConflictResolutionStrategy.mergeNotes,
  });

  Future<SyncPullApiResponse> pullChanges({
    DateTime? sinceUtc,
    int limit = 100,
  });
}

class SyncApiClient
    implements SyncApiGateway, AttachmentTelemetryGateway, ConflictApiGateway {
  SyncApiClient({
    required String baseUrl,
    http.Client? httpClient,
    Duration requestTimeout = const Duration(seconds: 20),
  })  : _baseUrl = baseUrl.endsWith('/')
            ? baseUrl.substring(0, baseUrl.length - 1)
            : baseUrl,
        _httpClient = httpClient ?? http.Client(),
        _requestTimeout = requestTimeout;

  final String _baseUrl;
  final http.Client _httpClient;
  final Duration _requestTimeout;

  @override
  Future<SyncPushApiResponse> pushMutations({
    required String deviceId,
    required List<OutboxMutationRecord> mutations,
    ConflictResolutionStrategy defaultStrategy =
        ConflictResolutionStrategy.mergeNotes,
  }) async {
    final uri = Uri.parse('$_baseUrl/api/v1/sync/push');
    final body = jsonEncode({
      'deviceId': deviceId,
      'defaultConflictStrategy': defaultStrategy.apiValue,
      'mutations': mutations.map(_serializeMutation).toList(),
    });

    final response = await _httpClient
        .post(
          uri,
          headers: const {
            'Content-Type': 'application/json',
            'Accept': 'application/json',
          },
          body: body,
        )
        .timeout(_requestTimeout);

    if (response.statusCode < 200 || response.statusCode >= 300) {
      throw _parseError(response);
    }

    final decoded = jsonDecode(response.body) as Map<String, dynamic>;
    return SyncPushApiResponse.fromJson(decoded);
  }

  @override
  Future<SyncPullApiResponse> pullChanges({
    DateTime? sinceUtc,
    int limit = 100,
  }) async {
    final queryParams = <String, String>{
      'limit': limit.toString(),
      if (sinceUtc != null) 'sinceUtc': sinceUtc.toUtc().toIso8601String(),
    };
    final uri = Uri.parse('$_baseUrl/api/v1/sync/pull')
        .replace(queryParameters: queryParams);

    final response = await _httpClient.get(
      uri,
      headers: const {'Accept': 'application/json'},
    ).timeout(_requestTimeout);

    if (response.statusCode < 200 || response.statusCode >= 300) {
      throw _parseError(response);
    }

    final decoded = jsonDecode(response.body) as Map<String, dynamic>;
    return SyncPullApiResponse.fromJson(decoded);
  }

  @override
  Future<AttachmentRegistrationResult> registerAttachment({
    required LocalAttachmentRecord attachment,
    required String deviceId,
  }) async {
    final uri = Uri.parse('$_baseUrl/api/v1/attachments/register');
    final body = jsonEncode({
      'workOrderId': attachment.workOrderId,
      'clientAttachmentId': attachment.clientAttachmentId,
      'fileName': attachment.fileName,
      'contentType': attachment.contentType,
      'sizeBytes': attachment.sizeBytes,
      'sha256Checksum': attachment.sha256Checksum,
      'storageUri': attachment.storageUri,
      'deviceId': deviceId,
      'capturedAtUtc': attachment.capturedAtUtc.toUtc().toIso8601String(),
    });

    final response = await _httpClient
        .post(
          uri,
          headers: const {
            'Content-Type': 'application/json',
            'Accept': 'application/json',
          },
          body: body,
        )
        .timeout(_requestTimeout);

    if (response.statusCode < 200 || response.statusCode >= 300) {
      throw _parseError(response);
    }

    final decoded = jsonDecode(response.body) as Map<String, dynamic>;
    return AttachmentRegistrationResult(
      serverId: (decoded['id'] ?? '').toString(),
      clientAttachmentId: (decoded['clientAttachmentId'] ?? '').toString(),
      created: response.statusCode == 201,
      uploadedAtUtc: DateTime.parse(
        (decoded['uploadedAtUtc'] ?? DateTime.now().toUtc().toIso8601String())
            .toString(),
      ).toUtc(),
    );
  }

  @override
  Future<void> sendDeviceHeartbeat(DeviceHeartbeatPayload payload) async {
    final uri = Uri.parse('$_baseUrl/api/v1/devices/heartbeat');
    final response = await _httpClient
        .post(
          uri,
          headers: const {
            'Content-Type': 'application/json',
            'Accept': 'application/json',
          },
          body: jsonEncode(payload.toJson()),
        )
        .timeout(_requestTimeout);

    if (response.statusCode < 200 || response.statusCode >= 300) {
      throw _parseError(response);
    }
  }

  @override
  Future<List<ConflictItem>> fetchPendingConflicts() async {
    final uri = Uri.parse('$_baseUrl/api/v1/conflicts')
        .replace(queryParameters: const {'status': 'Pending'});
    final response = await _httpClient.get(
      uri,
      headers: const {'Accept': 'application/json'},
    ).timeout(_requestTimeout);

    if (response.statusCode < 200 || response.statusCode >= 300) {
      throw _parseError(response);
    }

    final decoded = jsonDecode(response.body);
    if (decoded is! List<dynamic>) {
      return const <ConflictItem>[];
    }

    return decoded
        .whereType<Map<String, dynamic>>()
        .map(ConflictItem.fromJson)
        .toList();
  }

  @override
  Future<ConflictItem> resolveConflict({
    required String conflictId,
    required ConflictResolutionChoice choice,
    required String resolvedBy,
    String? resolutionNotes,
  }) async {
    final uri = Uri.parse('$_baseUrl/api/v1/conflicts/$conflictId/resolve');
    final payload = <String, dynamic>{
      'strategy': choice.apiStrategy,
      'resolvedBy': resolvedBy.trim(),
      if (resolutionNotes != null && resolutionNotes.trim().isNotEmpty)
        'resolutionNotes': resolutionNotes.trim(),
    };

    final response = await _httpClient
        .post(
          uri,
          headers: const {
            'Content-Type': 'application/json',
            'Accept': 'application/json',
          },
          body: jsonEncode(payload),
        )
        .timeout(_requestTimeout);

    if (response.statusCode < 200 || response.statusCode >= 300) {
      throw _parseError(response);
    }

    final decoded = jsonDecode(response.body) as Map<String, dynamic>;
    return ConflictItem.fromJson(decoded);
  }

  Map<String, dynamic> _serializeMutation(OutboxMutationRecord item) {
    final payload = item.decodePayload();
    return {
      'clientMutationId': item.clientMutationId,
      'entityId': item.entityId,
      'operation': item.operation.apiValue,
      'baseVersion': item.baseVersion,
      'conflictStrategy': item.conflictStrategy.apiValue,
      'orderCode': payload['orderCode'],
      'customerName': payload['customerName'],
      'siteAddress': payload['siteAddress'],
      'technicianName': payload['technicianName'],
      'status': payload['status'] ?? WorkOrderStatus.assigned.apiValue,
      'priority': payload['priority'] ?? WorkOrderPriority.medium.apiValue,
      'notes': payload['notes'],
      'checklistJson': payload['checklistJson'],
      'latitude': payload['latitude'],
      'longitude': payload['longitude'],
      'clientTimestampUtc': item.createdAtUtc.toUtc().toIso8601String(),
    };
  }

  SyncApiException _parseError(http.Response response) {
    try {
      final decoded = jsonDecode(response.body);
      if (decoded is Map<String, dynamic>) {
        final detail = decoded['detail']?.toString();
        final title = decoded['title']?.toString();
        final message = (detail != null && detail.isNotEmpty)
            ? detail
            : (title ?? 'Sync API returned HTTP ${response.statusCode}');
        return SyncApiException(
          statusCode: response.statusCode,
          message: message,
        );
      }
    } catch (_) {
      // Fallback to raw HTTP status message.
    }
    return SyncApiException(
      statusCode: response.statusCode,
      message: 'Sync API error (HTTP ${response.statusCode})',
    );
  }

  void dispose() {
    _httpClient.close();
  }
}
