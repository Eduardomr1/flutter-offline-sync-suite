import 'dart:convert';

enum ConflictResolutionChoice {
  keepServer('ServerWins', 'Keep Server'),
  keepClient('ClientWins', 'Keep Local'),
  mergeNotes('MergeNotes', 'Merge Notes');

  const ConflictResolutionChoice(this.apiStrategy, this.label);

  final String apiStrategy;
  final String label;
}

enum ConflictRecordStatus {
  pending('Pending'),
  resolvedKeepServer('ResolvedKeepServer'),
  resolvedKeepClient('ResolvedKeepClient'),
  resolvedMerged('ResolvedMerged');

  const ConflictRecordStatus(this.apiValue);

  final String apiValue;

  bool get isPending => this == ConflictRecordStatus.pending;

  static ConflictRecordStatus fromApi(String raw) {
    final normalized = raw.trim().toLowerCase();
    for (final value in ConflictRecordStatus.values) {
      if (value.apiValue.toLowerCase() == normalized) {
        return value;
      }
    }
    return ConflictRecordStatus.pending;
  }
}

class ConflictItem {
  const ConflictItem({
    required this.id,
    required this.workOrderId,
    required this.deviceId,
    required this.clientPayloadJson,
    required this.serverSnapshotJson,
    required this.conflictReason,
    required this.status,
    required this.detectedAtUtc,
    this.resolutionNotes,
    this.resolvedAtUtc,
    this.resolvedBy,
  });

  final String id;
  final String workOrderId;
  final String deviceId;
  final String clientPayloadJson;
  final String serverSnapshotJson;
  final String conflictReason;
  final ConflictRecordStatus status;
  final String? resolutionNotes;
  final DateTime detectedAtUtc;
  final DateTime? resolvedAtUtc;
  final String? resolvedBy;

  bool get isPending => status.isPending;

  Map<String, dynamic> decodeClientPayload() => _decodeJsonMap(clientPayloadJson);

  Map<String, dynamic> decodeServerSnapshot() =>
      _decodeJsonMap(serverSnapshotJson);

  factory ConflictItem.fromJson(Map<String, dynamic> json) {
    return ConflictItem(
      id: (json['id'] ?? '').toString(),
      workOrderId: (json['workOrderId'] ?? '').toString(),
      deviceId: (json['deviceId'] ?? '').toString(),
      clientPayloadJson: (json['clientPayloadJson'] ?? '{}').toString(),
      serverSnapshotJson: (json['serverSnapshotJson'] ?? '{}').toString(),
      conflictReason: (json['conflictReason'] ?? '').toString(),
      status: ConflictRecordStatus.fromApi(
        (json['status'] ?? 'Pending').toString(),
      ),
      resolutionNotes: json['resolutionNotes']?.toString(),
      detectedAtUtc: DateTime.parse(
        (json['detectedAtUtc'] ?? DateTime.now().toUtc().toIso8601String())
            .toString(),
      ).toUtc(),
      resolvedAtUtc: json['resolvedAtUtc'] != null
          ? DateTime.tryParse(json['resolvedAtUtc'].toString())?.toUtc()
          : null,
      resolvedBy: json['resolvedBy']?.toString(),
    );
  }

  static Map<String, dynamic> _decodeJsonMap(String raw) {
    try {
      final decoded = jsonDecode(raw);
      if (decoded is Map<String, dynamic>) {
        return decoded;
      }
    } catch (_) {
      // Fallback to empty map when payload is not a JSON object.
    }
    return const <String, dynamic>{};
  }
}

class ConflictSummary {
  const ConflictSummary({
    required this.totalCount,
    required this.pendingCount,
    required this.resolvedKeepServerCount,
    required this.resolvedKeepClientCount,
    required this.resolvedMergedCount,
    this.oldestPendingDetectedAtUtc,
    this.oldestPendingAgeMinutes,
  });

  final int totalCount;
  final int pendingCount;
  final int resolvedKeepServerCount;
  final int resolvedKeepClientCount;
  final int resolvedMergedCount;
  final DateTime? oldestPendingDetectedAtUtc;
  final double? oldestPendingAgeMinutes;
}

abstract interface class ConflictApiGateway {
  Future<List<ConflictItem>> fetchPendingConflicts();

  Future<ConflictItem> resolveConflict({
    required String conflictId,
    required ConflictResolutionChoice choice,
    required String resolvedBy,
    String? resolutionNotes,
  });
}

class ConflictResolutionService {
  ConflictResolutionService({
    ConflictApiGateway? gateway,
  }) : _gateway = gateway;

  final ConflictApiGateway? _gateway;
  final List<ConflictItem> _cachedPending = <ConflictItem>[];

  List<ConflictItem> get cachedPending =>
      List<ConflictItem>.unmodifiable(_cachedPending);

  Map<String, dynamic> mergeWorkOrderFields({
    required Map<String, dynamic> serverSnapshot,
    required Map<String, dynamic> clientPayload,
    required ConflictResolutionChoice choice,
  }) {
    switch (choice) {
      case ConflictResolutionChoice.keepServer:
        return Map<String, dynamic>.from(serverSnapshot);
      case ConflictResolutionChoice.keepClient:
        return Map<String, dynamic>.from(clientPayload);
      case ConflictResolutionChoice.mergeNotes:
        final merged = Map<String, dynamic>.from(serverSnapshot);
        for (final entry in clientPayload.entries) {
          if (!merged.containsKey(entry.key) || merged[entry.key] == null) {
            merged[entry.key] = entry.value;
          }
        }

        final serverNotes = (serverSnapshot['notes'] ?? '').toString().trim();
        final clientNotes = (clientPayload['notes'] ?? '').toString().trim();

        if (serverNotes.isEmpty) {
          merged['notes'] = clientNotes;
        } else if (clientNotes.isEmpty || serverNotes == clientNotes) {
          merged['notes'] = serverNotes;
        } else {
          merged['notes'] = '$serverNotes\n[Offline Merge] $clientNotes';
        }
        return merged;
    }
  }

  ConflictSummary computeSummary(
    List<ConflictItem> items, {
    DateTime? nowUtc,
  }) {
    final referenceUtc = (nowUtc ?? DateTime.now().toUtc()).toUtc();
    var pendingCount = 0;
    var keepServerCount = 0;
    var keepClientCount = 0;
    var mergedCount = 0;
    DateTime? oldestPending;

    for (final item in items) {
      switch (item.status) {
        case ConflictRecordStatus.pending:
          pendingCount++;
          if (oldestPending == null ||
              item.detectedAtUtc.isBefore(oldestPending)) {
            oldestPending = item.detectedAtUtc;
          }
        case ConflictRecordStatus.resolvedKeepServer:
          keepServerCount++;
        case ConflictRecordStatus.resolvedKeepClient:
          keepClientCount++;
        case ConflictRecordStatus.resolvedMerged:
          mergedCount++;
      }
    }

    double? oldestAgeMinutes;
    if (oldestPending != null) {
      final diffSeconds = referenceUtc.difference(oldestPending).inSeconds;
      final clampedMinutes = diffSeconds > 0 ? diffSeconds / 60.0 : 0.0;
      oldestAgeMinutes = double.parse(clampedMinutes.toStringAsFixed(2));
    }

    return ConflictSummary(
      totalCount: items.length,
      pendingCount: pendingCount,
      resolvedKeepServerCount: keepServerCount,
      resolvedKeepClientCount: keepClientCount,
      resolvedMergedCount: mergedCount,
      oldestPendingDetectedAtUtc: oldestPending,
      oldestPendingAgeMinutes: oldestAgeMinutes,
    );
  }

  Future<List<ConflictItem>> loadPendingConflicts() async {
    final gateway = _gateway;
    if (gateway == null) {
      return cachedPending;
    }

    final fetched = await gateway.fetchPendingConflicts();
    _cachedPending
      ..clear()
      ..addAll(fetched.where((item) => item.isPending));
    return cachedPending;
  }

  Future<ConflictItem> resolveConflict({
    required String conflictId,
    required ConflictResolutionChoice choice,
    required String resolvedBy,
    String? resolutionNotes,
  }) async {
    if (conflictId.trim().isEmpty) {
      throw ArgumentError.value(
        conflictId,
        'conflictId',
        'Conflict ID is required.',
      );
    }

    if (resolvedBy.trim().isEmpty) {
      throw ArgumentError.value(
        resolvedBy,
        'resolvedBy',
        'ResolvedBy is required.',
      );
    }

    final gateway = _gateway;
    if (gateway == null) {
      throw StateError('ConflictApiGateway is not configured.');
    }

    final resolved = await gateway.resolveConflict(
      conflictId: conflictId.trim(),
      choice: choice,
      resolvedBy: resolvedBy.trim(),
      resolutionNotes: resolutionNotes?.trim(),
    );

    _cachedPending.removeWhere((item) => item.id == conflictId.trim());
    return resolved;
  }
}
