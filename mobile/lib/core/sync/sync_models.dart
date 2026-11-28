import 'dart:convert';

enum WorkOrderStatus {
  assigned('Assigned', 'Assigned'),
  inProgress('InProgress', 'In Progress'),
  completed('Completed', 'Completed'),
  cancelled('Cancelled', 'Cancelled');

  const WorkOrderStatus(this.apiValue, this.label);
  final String apiValue;
  final String label;

  static WorkOrderStatus fromApi(String value) {
    return WorkOrderStatus.values.firstWhere(
      (e) => e.apiValue.toLowerCase() == value.toLowerCase(),
      orElse: () => WorkOrderStatus.assigned,
    );
  }
}

enum WorkOrderPriority {
  low('Low', 'Low'),
  medium('Medium', 'Medium'),
  high('High', 'High'),
  critical('Critical', 'Critical');

  const WorkOrderPriority(this.apiValue, this.label);
  final String apiValue;
  final String label;

  static WorkOrderPriority fromApi(String value) {
    return WorkOrderPriority.values.firstWhere(
      (e) => e.apiValue.toLowerCase() == value.toLowerCase(),
      orElse: () => WorkOrderPriority.medium,
    );
  }
}

enum SyncOperationType {
  create('Create'),
  update('Update'),
  delete('Delete');

  const SyncOperationType(this.apiValue);
  final String apiValue;

  static SyncOperationType fromApi(String value) {
    return SyncOperationType.values.firstWhere(
      (e) => e.apiValue.toLowerCase() == value.toLowerCase(),
      orElse: () => SyncOperationType.update,
    );
  }
}

enum ConflictResolutionStrategy {
  serverWins('ServerWins'),
  clientWins('ClientWins'),
  mergeNotes('MergeNotes');

  const ConflictResolutionStrategy(this.apiValue);
  final String apiValue;

  static ConflictResolutionStrategy fromApi(String value) {
    return ConflictResolutionStrategy.values.firstWhere(
      (e) => e.apiValue.toLowerCase() == value.toLowerCase(),
      orElse: () => ConflictResolutionStrategy.mergeNotes,
    );
  }
}

enum LocalSyncBadge {
  synced('synced'),
  pending('pending'),
  conflicted('conflicted');

  const LocalSyncBadge(this.dbValue);
  final String dbValue;

  static LocalSyncBadge fromDb(String value) {
    return LocalSyncBadge.values.firstWhere(
      (e) => e.dbValue == value,
      orElse: () => LocalSyncBadge.synced,
    );
  }
}

enum OutboxEntryStatus {
  pending('pending'),
  syncing('syncing'),
  failed('failed'),
  conflicted('conflicted');

  const OutboxEntryStatus(this.dbValue);
  final String dbValue;

  static OutboxEntryStatus fromDb(String value) {
    return OutboxEntryStatus.values.firstWhere(
      (e) => e.dbValue == value,
      orElse: () => OutboxEntryStatus.pending,
    );
  }
}

class ChecklistItem {
  const ChecklistItem({
    required this.label,
    required this.completed,
  });

  final String label;
  final bool completed;

  ChecklistItem copyWith({String? label, bool? completed}) {
    return ChecklistItem(
      label: label ?? this.label,
      completed: completed ?? this.completed,
    );
  }

  Map<String, dynamic> toJson() => {
        'label': label,
        'completed': completed,
      };

  factory ChecklistItem.fromJson(Map<String, dynamic> json) {
    return ChecklistItem(
      label: (json['label'] ?? '').toString(),
      completed: json['completed'] == true,
    );
  }

  static List<ChecklistItem> decodeList(String rawJson) {
    try {
      final decoded = jsonDecode(rawJson);
      if (decoded is! List) return const [];
      return decoded
          .whereType<Map<String, dynamic>>()
          .map(ChecklistItem.fromJson)
          .toList();
    } catch (_) {
      return const [];
    }
  }

  static String encodeList(List<ChecklistItem> items) {
    return jsonEncode(items.map((e) => e.toJson()).toList());
  }
}

class WorkOrderRecord {
  const WorkOrderRecord({
    required this.id,
    required this.orderCode,
    required this.customerName,
    required this.siteAddress,
    required this.technicianName,
    required this.status,
    required this.priority,
    required this.notes,
    required this.checklistJson,
    this.latitude,
    this.longitude,
    required this.version,
    required this.syncBadge,
    this.lastConflictSummary,
    required this.updatedAtUtc,
    this.deletedAtUtc,
  });

  final String id;
  final String orderCode;
  final String customerName;
  final String siteAddress;
  final String technicianName;
  final WorkOrderStatus status;
  final WorkOrderPriority priority;
  final String notes;
  final String checklistJson;
  final double? latitude;
  final double? longitude;
  final int version;
  final LocalSyncBadge syncBadge;
  final String? lastConflictSummary;
  final DateTime updatedAtUtc;
  final DateTime? deletedAtUtc;

  bool get isDeleted => deletedAtUtc != null;

  List<ChecklistItem> get checklist => ChecklistItem.decodeList(checklistJson);

  WorkOrderRecord copyWith({
    String? orderCode,
    String? customerName,
    String? siteAddress,
    String? technicianName,
    WorkOrderStatus? status,
    WorkOrderPriority? priority,
    String? notes,
    String? checklistJson,
    double? latitude,
    double? longitude,
    int? version,
    LocalSyncBadge? syncBadge,
    String? lastConflictSummary,
    bool clearConflictSummary = false,
    DateTime? updatedAtUtc,
    DateTime? deletedAtUtc,
    bool clearDeletedAt = false,
  }) {
    return WorkOrderRecord(
      id: id,
      orderCode: orderCode ?? this.orderCode,
      customerName: customerName ?? this.customerName,
      siteAddress: siteAddress ?? this.siteAddress,
      technicianName: technicianName ?? this.technicianName,
      status: status ?? this.status,
      priority: priority ?? this.priority,
      notes: notes ?? this.notes,
      checklistJson: checklistJson ?? this.checklistJson,
      latitude: latitude ?? this.latitude,
      longitude: longitude ?? this.longitude,
      version: version ?? this.version,
      syncBadge: syncBadge ?? this.syncBadge,
      lastConflictSummary: clearConflictSummary
          ? null
          : (lastConflictSummary ?? this.lastConflictSummary),
      updatedAtUtc: updatedAtUtc ?? this.updatedAtUtc,
      deletedAtUtc:
          clearDeletedAt ? null : (deletedAtUtc ?? this.deletedAtUtc),
    );
  }
}

class OutboxMutationRecord {
  const OutboxMutationRecord({
    required this.id,
    required this.clientMutationId,
    required this.entityId,
    required this.operation,
    required this.baseVersion,
    required this.payloadJson,
    required this.conflictStrategy,
    required this.status,
    required this.retryCount,
    this.lastError,
    this.nextRetryAtUtc,
    required this.createdAtUtc,
    required this.updatedAtUtc,
  });

  final int id;
  final String clientMutationId;
  final String entityId;
  final SyncOperationType operation;
  final int baseVersion;
  final String payloadJson;
  final ConflictResolutionStrategy conflictStrategy;
  final OutboxEntryStatus status;
  final int retryCount;
  final String? lastError;
  final DateTime? nextRetryAtUtc;
  final DateTime createdAtUtc;
  final DateTime updatedAtUtc;

  Map<String, dynamic> decodePayload() {
    final decoded = jsonDecode(payloadJson);
    if (decoded is Map<String, dynamic>) {
      return decoded;
    }
    return const <String, dynamic>{};
  }
}

class SyncCycleReport {
  const SyncCycleReport({
    required this.startedAtUtc,
    required this.completedAtUtc,
    required this.pushedApplied,
    required this.pushedDuplicatesIgnored,
    required this.pushedConflictsResolved,
    required this.pulledChanges,
    required this.pulledTombstones,
    this.errorMessage,
  });

  final DateTime startedAtUtc;
  final DateTime completedAtUtc;
  final int pushedApplied;
  final int pushedDuplicatesIgnored;
  final int pushedConflictsResolved;
  final int pulledChanges;
  final int pulledTombstones;
  final String? errorMessage;

  bool get succeeded => errorMessage == null;
}
