using System.Diagnostics.Metrics;

namespace FieldSync.Api.Observability;

public sealed class FieldSyncMetrics : IDisposable
{
    public const string MeterName = "FieldSync.Sync";

    private readonly Meter _meter;
    private readonly Counter<long> _pushBatchesTotal;
    private readonly Counter<long> _mutationsAppliedTotal;
    private readonly Counter<long> _mutationsDuplicateIgnoredTotal;
    private readonly Counter<long> _mutationsConflictResolvedTotal;
    private readonly Counter<long> _pullRequestsTotal;
    private readonly Histogram<int> _pullRecordsReturned;

    public FieldSyncMetrics()
    {
        _meter = new Meter(MeterName, "1.0.0");

        _pushBatchesTotal = _meter.CreateCounter<long>(
            name: "fieldsync.sync.push.batches",
            unit: "{batch}",
            description: "Total number of offline sync push batches processed.");

        _mutationsAppliedTotal = _meter.CreateCounter<long>(
            name: "fieldsync.sync.mutations.applied",
            unit: "{mutation}",
            description: "Total number of offline sync mutations applied.");

        _mutationsDuplicateIgnoredTotal = _meter.CreateCounter<long>(
            name: "fieldsync.sync.mutations.duplicate_ignored",
            unit: "{mutation}",
            description: "Total number of idempotent duplicate sync mutations ignored.");

        _mutationsConflictResolvedTotal = _meter.CreateCounter<long>(
            name: "fieldsync.sync.mutations.conflict_resolved",
            unit: "{mutation}",
            description: "Total number of sync mutations resolved via conflict policy.");

        _pullRequestsTotal = _meter.CreateCounter<long>(
            name: "fieldsync.sync.pull.requests",
            unit: "{request}",
            description: "Total number of incremental delta sync pull requests served.");

        _pullRecordsReturned = _meter.CreateHistogram<int>(
            name: "fieldsync.sync.pull.records",
            unit: "{record}",
            description: "Distribution of work order records returned per delta sync pull.");
    }

    public void RecordPushBatch(int appliedCount, int duplicateIgnoredCount, int conflictResolvedCount)
    {
        _pushBatchesTotal.Add(1);

        if (appliedCount > 0)
        {
            _mutationsAppliedTotal.Add(appliedCount);
        }

        if (duplicateIgnoredCount > 0)
        {
            _mutationsDuplicateIgnoredTotal.Add(duplicateIgnoredCount);
        }

        if (conflictResolvedCount > 0)
        {
            _mutationsConflictResolvedTotal.Add(conflictResolvedCount);
        }
    }

    public void RecordPull(int recordCount)
    {
        _pullRequestsTotal.Add(1);
        _pullRecordsReturned.Record(recordCount);
    }

    public void Dispose()
    {
        _meter.Dispose();
    }
}
