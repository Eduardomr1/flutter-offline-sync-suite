using FieldSync.Application.Abstractions;
using FieldSync.Application.Contracts;
using FieldSync.Domain.Entities;
using FieldSync.Domain.Enums;
using FieldSync.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FieldSync.Application.Services;

public interface IWorkOrderService
{
    Task<PagedWorkOrdersResponse> ListAsync(
        WorkOrderStatus? status = null,
        bool includeDeleted = false,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default);

    Task<FieldWorkOrderDto> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<FieldWorkOrderDto> CreateAsync(CreateWorkOrderRequest request, CancellationToken ct = default);
    Task<FieldWorkOrderDto> UpdateAsync(Guid id, UpdateWorkOrderRequest request, CancellationToken ct = default);
    Task<FieldWorkOrderDto> SoftDeleteAsync(Guid id, long expectedVersion, CancellationToken ct = default);
}

public sealed class WorkOrderService : IWorkOrderService
{
    private readonly IFieldSyncDbContext _dbContext;
    private readonly IDateTimeProvider _clock;
    private readonly IValidator<CreateWorkOrderRequest> _createValidator;
    private readonly IValidator<UpdateWorkOrderRequest> _updateValidator;

    public WorkOrderService(
        IFieldSyncDbContext dbContext,
        IDateTimeProvider clock,
        IValidator<CreateWorkOrderRequest> createValidator,
        IValidator<UpdateWorkOrderRequest> updateValidator)
    {
        _dbContext = dbContext;
        _clock = clock;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
    }

    public async Task<PagedWorkOrdersResponse> ListAsync(
        WorkOrderStatus? status = null,
        bool includeDeleted = false,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize, 1, 200);

        var query = _dbContext.FieldWorkOrders.AsNoTracking();

        if (!includeDeleted)
        {
            query = query.Where(o => o.DeletedAtUtc == null);
        }

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(o => o.UpdatedAtUtc)
            .ThenBy(o => o.Id)
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToListAsync(ct);

        return new PagedWorkOrdersResponse(
            Page: normalizedPage,
            PageSize: normalizedPageSize,
            TotalCount: totalCount,
            Items: items.Select(o => o.ToDto()).ToList());
    }

    public async Task<FieldWorkOrderDto> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _dbContext.FieldWorkOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        if (entity is null)
        {
            throw new WorkOrderNotFoundException(id);
        }

        return entity.ToDto();
    }

    public async Task<FieldWorkOrderDto> CreateAsync(CreateWorkOrderRequest request, CancellationToken ct = default)
    {
        await _createValidator.ValidateAndThrowAsync(request, ct);

        var normalizedCode = request.OrderCode.Trim().ToUpperInvariant();
        var duplicateCode = await _dbContext.FieldWorkOrders
            .AsNoTracking()
            .AnyAsync(o => o.OrderCode == normalizedCode, ct);

        if (duplicateCode)
        {
            throw new DomainValidationException(
                $"Work order code '{normalizedCode}' already exists.",
                new Dictionary<string, string[]>
                {
                    ["orderCode"] = [$"Work order code '{normalizedCode}' already exists."]
                });
        }

        var entity = FieldWorkOrder.Create(
            id: Guid.NewGuid(),
            orderCode: normalizedCode,
            customerName: request.CustomerName,
            siteAddress: request.SiteAddress,
            technicianName: request.TechnicianName,
            status: request.Status,
            priority: request.Priority,
            notes: request.Notes,
            checklistJson: request.ChecklistJson,
            latitude: request.Latitude,
            longitude: request.Longitude,
            clientMutationId: request.ClientMutationId,
            utcNow: _clock.UtcNow);

        _dbContext.FieldWorkOrders.Add(entity);
        await _dbContext.SaveChangesAsync(ct);

        return entity.ToDto();
    }

    public async Task<FieldWorkOrderDto> UpdateAsync(Guid id, UpdateWorkOrderRequest request, CancellationToken ct = default)
    {
        await _updateValidator.ValidateAndThrowAsync(request, ct);

        var entity = await _dbContext.FieldWorkOrders
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        if (entity is null)
        {
            throw new WorkOrderNotFoundException(id);
        }

        if (entity.Version != request.ExpectedVersion)
        {
            throw new ConcurrencyConflictException(id, request.ExpectedVersion, entity.Version);
        }

        entity.Update(
            customerName: request.CustomerName,
            siteAddress: request.SiteAddress,
            technicianName: request.TechnicianName,
            status: request.Status,
            priority: request.Priority,
            notes: request.Notes,
            checklistJson: request.ChecklistJson,
            latitude: request.Latitude,
            longitude: request.Longitude,
            clientMutationId: request.ClientMutationId,
            utcNow: _clock.UtcNow);

        await _dbContext.SaveChangesAsync(ct);

        return entity.ToDto();
    }

    public async Task<FieldWorkOrderDto> SoftDeleteAsync(Guid id, long expectedVersion, CancellationToken ct = default)
    {
        var entity = await _dbContext.FieldWorkOrders
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        if (entity is null)
        {
            throw new WorkOrderNotFoundException(id);
        }

        if (entity.Version != expectedVersion)
        {
            throw new ConcurrencyConflictException(id, expectedVersion, entity.Version);
        }

        entity.SoftDelete(clientMutationId: null, utcNow: _clock.UtcNow);
        await _dbContext.SaveChangesAsync(ct);

        return entity.ToDto();
    }
}
