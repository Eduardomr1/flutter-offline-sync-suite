using System.Data;
using System.Globalization;
using Dapper;
using FieldSync.Application.Abstractions;
using FieldSync.Application.Contracts;
using FieldSync.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FieldSync.Infrastructure.Persistence;

public sealed class DapperSyncReadRepository : ISyncReadRepository
{
    private readonly FieldSyncDbContext _dbContext;

    public DapperSyncReadRepository(FieldSyncDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<FieldWorkOrderDto>> GetDeltaWorkOrdersAsync(
        DateTime? sinceUtc,
        int limit,
        CancellationToken ct = default)
    {
        var connection = _dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(ct);
        }

        try
        {
            var isSqlServer = _dbContext.Database.IsSqlServer();
            string sql;
            object parameters;

            if (isSqlServer)
            {
                sql = """
                    SELECT TOP (@Limit)
                        Id,
                        OrderCode,
                        CustomerName,
                        SiteAddress,
                        TechnicianName,
                        Status,
                        Priority,
                        Notes,
                        ChecklistJson,
                        Latitude,
                        Longitude,
                        Version,
                        ClientMutationId,
                        UpdatedAtUtc,
                        DeletedAtUtc
                    FROM sync.FieldWorkOrders
                    WHERE (@SinceUtc IS NULL OR UpdatedAtUtc >= @SinceUtc)
                    ORDER BY UpdatedAtUtc ASC, Id ASC;
                    """;
                parameters = new { Limit = limit, SinceUtc = sinceUtc };
            }
            else
            {
                sql = """
                    SELECT
                        Id,
                        OrderCode,
                        CustomerName,
                        SiteAddress,
                        TechnicianName,
                        Status,
                        Priority,
                        Notes,
                        ChecklistJson,
                        Latitude,
                        Longitude,
                        Version,
                        ClientMutationId,
                        UpdatedAtUtc,
                        DeletedAtUtc
                    FROM FieldWorkOrders
                    WHERE (@SinceUtc IS NULL OR UpdatedAtUtc >= @SinceUtc)
                    ORDER BY UpdatedAtUtc ASC, Id ASC
                    LIMIT @Limit;
                    """;
                var formattedSince = sinceUtc?.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture);
                parameters = new { Limit = limit, SinceUtc = formattedSince };
            }

            var command = new CommandDefinition(sql, parameters, cancellationToken: ct);
            var rows = await connection.QueryAsync<WorkOrderRawRow>(command);

            return rows.Select(MapWorkOrder).ToList();
        }
        finally
        {
            if (shouldClose && connection.State == ConnectionState.Open)
            {
                await connection.CloseAsync();
            }
        }
    }

    public async Task<IReadOnlyList<SyncAuditEntryDto>> GetDeviceAuditLogAsync(
        string? deviceId,
        int limit,
        CancellationToken ct = default)
    {
        var connection = _dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(ct);
        }

        try
        {
            var isSqlServer = _dbContext.Database.IsSqlServer();
            var sql = isSqlServer
                ? """
                  SELECT TOP (@Limit)
                      Id,
                      DeviceId,
                      ClientMutationId,
                      EntityId,
                      Operation,
                      Outcome,
                      ConflictStrategy,
                      ServerVersion,
                      ConflictDetails,
                      ProcessedAtUtc
                  FROM sync.SyncMutationAudits
                  WHERE (@DeviceId IS NULL OR DeviceId = @DeviceId)
                  ORDER BY ProcessedAtUtc DESC, Id DESC;
                  """
                : """
                  SELECT
                      Id,
                      DeviceId,
                      ClientMutationId,
                      EntityId,
                      Operation,
                      Outcome,
                      ConflictStrategy,
                      ServerVersion,
                      ConflictDetails,
                      ProcessedAtUtc
                  FROM SyncMutationAudits
                  WHERE (@DeviceId IS NULL OR DeviceId = @DeviceId)
                  ORDER BY ProcessedAtUtc DESC, Id DESC
                  LIMIT @Limit;
                  """;

            var command = new CommandDefinition(sql, new { DeviceId = deviceId, Limit = limit }, cancellationToken: ct);
            var rows = await connection.QueryAsync<SyncAuditRawRow>(command);

            return rows.Select(MapAudit).ToList();
        }
        finally
        {
            if (shouldClose && connection.State == ConnectionState.Open)
            {
                await connection.CloseAsync();
            }
        }
    }

    public async Task<DeviceSyncSummaryDto> GetDeviceSyncSummaryAsync(string deviceId, CancellationToken ct = default)
    {
        var connection = _dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(ct);
        }

        try
        {
            if (_dbContext.Database.IsSqlServer())
            {
                var spCommand = new CommandDefinition(
                    "sync.usp_GetDeviceSyncSummary",
                    new { DeviceId = deviceId },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: ct);

                var spRow = await connection.QuerySingleOrDefaultAsync<DeviceSummaryRawRow>(spCommand);
                if (spRow is not null)
                {
                    return MapSummary(deviceId, spRow);
                }
            }

            var tableOrders = _dbContext.Database.IsSqlServer() ? "sync.FieldWorkOrders" : "FieldWorkOrders";
            var tableAudits = _dbContext.Database.IsSqlServer() ? "sync.SyncMutationAudits" : "SyncMutationAudits";

            var sql = $"""
                SELECT
                    COUNT(*) AS TotalMutations,
                    COALESCE(SUM(CASE WHEN Outcome = 'Applied' THEN 1 ELSE 0 END), 0) AS AppliedCount,
                    COALESCE(SUM(CASE WHEN Outcome = 'DuplicateIgnored' THEN 1 ELSE 0 END), 0) AS DuplicateIgnoredCount,
                    COALESCE(SUM(CASE WHEN Outcome = 'ConflictResolved' THEN 1 ELSE 0 END), 0) AS ConflictResolvedCount,
                    (SELECT COUNT(*) FROM {tableOrders} WHERE DeletedAtUtc IS NULL) AS ActiveWorkOrderCount,
                    (SELECT COUNT(*) FROM {tableOrders} WHERE DeletedAtUtc IS NOT NULL) AS TombstoneCount,
                    MAX(ProcessedAtUtc) AS LastSyncedAtUtc
                FROM {tableAudits}
                WHERE DeviceId = @DeviceId;
                """;

            var command = new CommandDefinition(sql, new { DeviceId = deviceId }, cancellationToken: ct);
            var row = await connection.QuerySingleAsync<DeviceSummaryRawRow>(command);
            return MapSummary(deviceId, row);
        }
        finally
        {
            if (shouldClose && connection.State == ConnectionState.Open)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static FieldWorkOrderDto MapWorkOrder(WorkOrderRawRow row)
    {
        var deletedAt = ParseNullableUtcDateTime(row.DeletedAtUtc);
        return new FieldWorkOrderDto(
            Id: ParseGuid(row.Id),
            OrderCode: row.OrderCode,
            CustomerName: row.CustomerName,
            SiteAddress: row.SiteAddress,
            TechnicianName: row.TechnicianName,
            Status: Enum.Parse<WorkOrderStatus>(row.Status, ignoreCase: true),
            Priority: Enum.Parse<WorkOrderPriority>(row.Priority, ignoreCase: true),
            Notes: row.Notes,
            ChecklistJson: row.ChecklistJson,
            Latitude: ParseNullableDecimal(row.Latitude),
            Longitude: ParseNullableDecimal(row.Longitude),
            Version: row.Version,
            ClientMutationId: row.ClientMutationId,
            UpdatedAtUtc: ParseUtcDateTime(row.UpdatedAtUtc),
            DeletedAtUtc: deletedAt,
            IsDeleted: deletedAt.HasValue);
    }

    private static SyncAuditEntryDto MapAudit(SyncAuditRawRow row) =>
        new(
            Id: ParseGuid(row.Id),
            DeviceId: row.DeviceId,
            ClientMutationId: row.ClientMutationId,
            EntityId: ParseGuid(row.EntityId),
            Operation: Enum.Parse<SyncOperationType>(row.Operation, ignoreCase: true),
            Outcome: Enum.Parse<SyncMutationOutcome>(row.Outcome, ignoreCase: true),
            ConflictStrategy: string.IsNullOrWhiteSpace(row.ConflictStrategy)
                ? null
                : Enum.Parse<ConflictResolutionStrategy>(row.ConflictStrategy, ignoreCase: true),
            ServerVersion: row.ServerVersion,
            ConflictDetails: row.ConflictDetails,
            ProcessedAtUtc: ParseUtcDateTime(row.ProcessedAtUtc));

    private static DeviceSyncSummaryDto MapSummary(string deviceId, DeviceSummaryRawRow row) =>
        new(
            DeviceId: deviceId,
            TotalMutations: Convert.ToInt32(row.TotalMutations, CultureInfo.InvariantCulture),
            AppliedCount: Convert.ToInt32(row.AppliedCount, CultureInfo.InvariantCulture),
            DuplicateIgnoredCount: Convert.ToInt32(row.DuplicateIgnoredCount, CultureInfo.InvariantCulture),
            ConflictResolvedCount: Convert.ToInt32(row.ConflictResolvedCount, CultureInfo.InvariantCulture),
            ActiveWorkOrderCount: Convert.ToInt32(row.ActiveWorkOrderCount, CultureInfo.InvariantCulture),
            TombstoneCount: Convert.ToInt32(row.TombstoneCount, CultureInfo.InvariantCulture),
            LastSyncedAtUtc: ParseNullableUtcDateTime(row.LastSyncedAtUtc));

    private static Guid ParseGuid(object value) =>
        value switch
        {
            Guid guid => guid,
            string s => Guid.Parse(s),
            byte[] bytes => new Guid(bytes),
            _ => Guid.Parse(value.ToString()!)
        };

    private static DateTime ParseUtcDateTime(object value) =>
        value switch
        {
            DateTime dt => DateTime.SpecifyKind(dt, DateTimeKind.Utc),
            string s => DateTime.SpecifyKind(
                DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal),
                DateTimeKind.Utc),
            _ => DateTime.SpecifyKind(Convert.ToDateTime(value, CultureInfo.InvariantCulture), DateTimeKind.Utc)
        };

    private static DateTime? ParseNullableUtcDateTime(object? value) =>
        value is null or DBNull ? null : ParseUtcDateTime(value);

    private static decimal? ParseNullableDecimal(object? value) =>
        value is null or DBNull ? null : Convert.ToDecimal(value, CultureInfo.InvariantCulture);

    private sealed class WorkOrderRawRow
    {
        public object Id { get; init; } = default!;
        public string OrderCode { get; init; } = string.Empty;
        public string CustomerName { get; init; } = string.Empty;
        public string SiteAddress { get; init; } = string.Empty;
        public string TechnicianName { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public string Priority { get; init; } = string.Empty;
        public string Notes { get; init; } = string.Empty;
        public string ChecklistJson { get; init; } = "[]";
        public object? Latitude { get; init; }
        public object? Longitude { get; init; }
        public long Version { get; init; }
        public string? ClientMutationId { get; init; }
        public object UpdatedAtUtc { get; init; } = default!;
        public object? DeletedAtUtc { get; init; }
    }

    private sealed class SyncAuditRawRow
    {
        public object Id { get; init; } = default!;
        public string DeviceId { get; init; } = string.Empty;
        public string ClientMutationId { get; init; } = string.Empty;
        public object EntityId { get; init; } = default!;
        public string Operation { get; init; } = string.Empty;
        public string Outcome { get; init; } = string.Empty;
        public string? ConflictStrategy { get; init; }
        public long ServerVersion { get; init; }
        public string? ConflictDetails { get; init; }
        public object ProcessedAtUtc { get; init; } = default!;
    }

    private sealed class DeviceSummaryRawRow
    {
        public long TotalMutations { get; init; }
        public long AppliedCount { get; init; }
        public long DuplicateIgnoredCount { get; init; }
        public long ConflictResolvedCount { get; init; }
        public long ActiveWorkOrderCount { get; init; }
        public long TombstoneCount { get; init; }
        public object? LastSyncedAtUtc { get; init; }
    }
}
