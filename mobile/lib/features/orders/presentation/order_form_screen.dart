import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/sync/sync_models.dart';
import '../providers/orders_providers.dart';

class OrderFormScreen extends ConsumerStatefulWidget {
  const OrderFormScreen({super.key, this.existing});

  final WorkOrderRecord? existing;

  @override
  ConsumerState<OrderFormScreen> createState() => _OrderFormScreenState();
}

class _OrderFormScreenState extends ConsumerState<OrderFormScreen> {
  final _formKey = GlobalKey<FormState>();

  late final TextEditingController _orderCodeCtrl;
  late final TextEditingController _customerCtrl;
  late final TextEditingController _addressCtrl;
  late final TextEditingController _technicianCtrl;
  late final TextEditingController _notesCtrl;
  late final TextEditingController _latCtrl;
  late final TextEditingController _lngCtrl;
  late final TextEditingController _newStepCtrl;

  late WorkOrderStatus _status;
  late WorkOrderPriority _priority;
  late ConflictResolutionStrategy _conflictStrategy;
  late List<ChecklistItem> _checklist;
  bool _saving = false;

  @override
  void initState() {
    super.initState();
    final existing = widget.existing;
    _orderCodeCtrl = TextEditingController(
      text: existing?.orderCode ?? _generateDefaultOrderCode(),
    );
    _customerCtrl = TextEditingController(text: existing?.customerName ?? '');
    _addressCtrl = TextEditingController(text: existing?.siteAddress ?? '');
    _technicianCtrl = TextEditingController(
      text: existing?.technicianName ?? '',
    );
    _notesCtrl = TextEditingController(text: existing?.notes ?? '');
    _latCtrl = TextEditingController(
      text: existing?.latitude?.toStringAsFixed(6) ?? '',
    );
    _lngCtrl = TextEditingController(
      text: existing?.longitude?.toStringAsFixed(6) ?? '',
    );
    _newStepCtrl = TextEditingController();

    _status = existing?.status ?? WorkOrderStatus.assigned;
    _priority = existing?.priority ?? WorkOrderPriority.medium;
    _conflictStrategy = ConflictResolutionStrategy.mergeNotes;
    _checklist = existing != null
        ? List<ChecklistItem>.from(existing.checklist)
        : [
            const ChecklistItem(label: 'Safety lockout verified', completed: false),
            const ChecklistItem(label: 'Site photo & reading logged', completed: false),
          ];
  }

  @override
  void dispose() {
    _orderCodeCtrl.dispose();
    _customerCtrl.dispose();
    _addressCtrl.dispose();
    _technicianCtrl.dispose();
    _notesCtrl.dispose();
    _latCtrl.dispose();
    _lngCtrl.dispose();
    _newStepCtrl.dispose();
    super.dispose();
  }

  String _generateDefaultOrderCode() {
    final now = DateTime.now().toUtc();
    final suffix = (now.millisecondsSinceEpoch % 10000).toString().padLeft(4, '0');
    return 'WO-${now.year}-$suffix';
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) return;
    setState(() => _saving = true);

    final lat = double.tryParse(_latCtrl.text.trim());
    final lng = double.tryParse(_lngCtrl.text.trim());

    try {
      await ref.read(syncControllerProvider.notifier).saveWorkOrderOffline(
            existing: widget.existing,
            orderCode: _orderCodeCtrl.text,
            customerName: _customerCtrl.text,
            siteAddress: _addressCtrl.text,
            technicianName: _technicianCtrl.text,
            status: _status,
            priority: _priority,
            notes: _notesCtrl.text,
            checklist: _checklist,
            latitude: lat,
            longitude: lng,
            conflictStrategy: _conflictStrategy,
          );
      if (!mounted) return;
      Navigator.of(context).pop();
    } finally {
      if (mounted) {
        setState(() => _saving = false);
      }
    }
  }

  Future<void> _deleteOrder() async {
    final existing = widget.existing;
    if (existing == null) return;

    await ref
        .read(syncControllerProvider.notifier)
        .softDeleteWorkOrderOffline(existing);
    if (!mounted) return;
    Navigator.of(context).pop();
  }

  void _addChecklistStep() {
    final text = _newStepCtrl.text.trim();
    if (text.isEmpty) return;
    setState(() {
      _checklist.add(ChecklistItem(label: text, completed: false));
      _newStepCtrl.clear();
    });
  }

  @override
  Widget build(BuildContext context) {
    final isEditing = widget.existing != null;

    return Scaffold(
      appBar: AppBar(
        title: Text(isEditing ? 'Edit Work Order' : 'Create Work Order'),
        actions: [
          if (isEditing)
            IconButton(
              tooltip: 'Soft-delete offline',
              onPressed: _saving ? null : _deleteOrder,
              icon: const Icon(Icons.delete_outline),
            ),
        ],
      ),
      body: Form(
        key: _formKey,
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            TextFormField(
              controller: _orderCodeCtrl,
              enabled: !isEditing,
              decoration: const InputDecoration(
                labelText: 'Order Code',
                border: OutlineInputBorder(),
              ),
              validator: (v) =>
                  (v == null || v.trim().isEmpty) ? 'Order code required' : null,
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _customerCtrl,
              decoration: const InputDecoration(
                labelText: 'Customer Name',
                border: OutlineInputBorder(),
              ),
              validator: (v) =>
                  (v == null || v.trim().isEmpty) ? 'Customer required' : null,
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _addressCtrl,
              decoration: const InputDecoration(
                labelText: 'Site Address',
                border: OutlineInputBorder(),
              ),
              validator: (v) =>
                  (v == null || v.trim().isEmpty) ? 'Address required' : null,
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _technicianCtrl,
              decoration: const InputDecoration(
                labelText: 'Assigned Technician',
                border: OutlineInputBorder(),
              ),
              validator: (v) =>
                  (v == null || v.trim().isEmpty) ? 'Technician required' : null,
            ),
            const SizedBox(height: 16),
            Text('Status', style: Theme.of(context).textTheme.labelLarge),
            const SizedBox(height: 6),
            Wrap(
              spacing: 8,
              children: [
                for (final item in WorkOrderStatus.values)
                  ChoiceChip(
                    label: Text(item.label),
                    selected: _status == item,
                    onSelected: (_) => setState(() => _status = item),
                  ),
              ],
            ),
            const SizedBox(height: 16),
            Text('Priority', style: Theme.of(context).textTheme.labelLarge),
            const SizedBox(height: 6),
            Wrap(
              spacing: 8,
              children: [
                for (final item in WorkOrderPriority.values)
                  ChoiceChip(
                    label: Text(item.label),
                    selected: _priority == item,
                    onSelected: (_) => setState(() => _priority = item),
                  ),
              ],
            ),
            const SizedBox(height: 16),
            Text(
              'Conflict Resolution Policy',
              style: Theme.of(context).textTheme.labelLarge,
            ),
            const SizedBox(height: 6),
            Wrap(
              spacing: 8,
              children: [
                for (final policy in ConflictResolutionStrategy.values)
                  ChoiceChip(
                    label: Text(policy.apiValue),
                    selected: _conflictStrategy == policy,
                    onSelected: (_) => setState(() => _conflictStrategy = policy),
                  ),
              ],
            ),
            const SizedBox(height: 16),
            Row(
              children: [
                Expanded(
                  child: TextFormField(
                    controller: _latCtrl,
                    keyboardType: const TextInputType.numberWithOptions(
                      decimal: true,
                      signed: true,
                    ),
                    decoration: const InputDecoration(
                      labelText: 'GPS Latitude',
                      hintText: '32.715736',
                      border: OutlineInputBorder(),
                    ),
                    validator: (value) {
                      if (value == null || value.trim().isEmpty) return null;
                      final parsed = double.tryParse(value.trim());
                      if (parsed == null || parsed < -90 || parsed > 90) {
                        return '-90 to 90';
                      }
                      return null;
                    },
                  ),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: TextFormField(
                    controller: _lngCtrl,
                    keyboardType: const TextInputType.numberWithOptions(
                      decimal: true,
                      signed: true,
                    ),
                    decoration: const InputDecoration(
                      labelText: 'GPS Longitude',
                      hintText: '-117.161087',
                      border: OutlineInputBorder(),
                    ),
                    validator: (value) {
                      if (value == null || value.trim().isEmpty) return null;
                      final parsed = double.tryParse(value.trim());
                      if (parsed == null || parsed < -180 || parsed > 180) {
                        return '-180 to 180';
                      }
                      return null;
                    },
                  ),
                ),
              ],
            ),
            const SizedBox(height: 16),
            TextFormField(
              controller: _notesCtrl,
              maxLines: 4,
              decoration: const InputDecoration(
                labelText: 'Field Inspection Notes',
                alignLabelWithHint: true,
                border: OutlineInputBorder(),
              ),
            ),
            const SizedBox(height: 16),
            Text(
              'Inspection Checklist',
              style: Theme.of(context).textTheme.titleSmall,
            ),
            const SizedBox(height: 6),
            for (var i = 0; i < _checklist.length; i++)
              CheckboxListTile(
                contentPadding: EdgeInsets.zero,
                value: _checklist[i].completed,
                title: Text(_checklist[i].label),
                onChanged: (checked) {
                  setState(() {
                    _checklist[i] = _checklist[i].copyWith(
                      completed: checked ?? false,
                    );
                  });
                },
              ),
            Row(
              children: [
                Expanded(
                  child: TextField(
                    controller: _newStepCtrl,
                    decoration: const InputDecoration(
                      hintText: 'Add checklist step...',
                      border: OutlineInputBorder(),
                      isDense: true,
                    ),
                    onSubmitted: (_) => _addChecklistStep(),
                  ),
                ),
                const SizedBox(width: 8),
                IconButton.filledTonal(
                  onPressed: _addChecklistStep,
                  icon: const Icon(Icons.add),
                ),
              ],
            ),
            const SizedBox(height: 24),
            FilledButton.icon(
              onPressed: _saving ? null : _submit,
              icon: const Icon(Icons.save_outlined),
              label: Text(
                _saving
                    ? 'Saving to local SQLite...'
                    : 'Save & Queue Offline Mutation',
              ),
            ),
          ],
        ),
      ),
    );
  }
}
