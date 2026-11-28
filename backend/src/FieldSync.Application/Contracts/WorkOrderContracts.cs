using FieldSync.Domain.Enums;

namespace FieldSync.Application.Contracts;

public sealed record CreateWorkOrderRequest(
    string OrderCode,
    string CustomerName,
    string SiteAddress,
    string TechnicianName,
    WorkOrderStatus Status = WorkOrderStatus.Assigned,
    WorkOrderPriority Priority = WorkOrderPriority.Medium,
    string? Notes = null,
    string? ChecklistJson = null,
    decimal? Latitude = null,
    decimal? Longitude = null,
    string? ClientMutationId = null);

public sealed record UpdateWorkOrderRequest(
    string CustomerName,
    string SiteAddress,
    string TechnicianName,
    WorkOrderStatus Status,
    WorkOrderPriority Priority,
    string? Notes,
    string? ChecklistJson,
    decimal? Latitude,
    decimal? Longitude,
    long ExpectedVersion,
    string? ClientMutationId = null);

public sealed record PagedWorkOrdersResponse(
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<FieldWorkOrderDto> Items);
