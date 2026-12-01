using FieldSync.Application.Abstractions;
using FieldSync.Application.Contracts;
using FieldSync.Domain.Entities;
using FieldSync.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FieldSync.Application.Services;

public interface IAttachmentService
{
    Task<RegisterAttachmentResult> RegisterAsync(RegisterAttachmentRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<OrderAttachmentDto>> GetByWorkOrderIdAsync(Guid workOrderId, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

public sealed class AttachmentService : IAttachmentService
{
    private readonly IFieldSyncDbContext _dbContext;
    private readonly IDateTimeProvider _clock;
    private readonly IValidator<RegisterAttachmentRequest> _registerValidator;

    public AttachmentService(
        IFieldSyncDbContext dbContext,
        IDateTimeProvider clock,
        IValidator<RegisterAttachmentRequest> registerValidator)
    {
        _dbContext = dbContext;
        _clock = clock;
        _registerValidator = registerValidator;
    }

    public async Task<RegisterAttachmentResult> RegisterAsync(
        RegisterAttachmentRequest request,
        CancellationToken ct = default)
    {
        await _registerValidator.ValidateAndThrowAsync(request, ct);

        var normalizedClientAttachmentId = request.ClientAttachmentId.Trim();

        var existing = await _dbContext.OrderAttachments
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.ClientAttachmentId == normalizedClientAttachmentId, ct);

        if (existing is not null)
        {
            return new RegisterAttachmentResult(existing.ToDto(), Created: false);
        }

        var workOrderExists = await _dbContext.FieldWorkOrders
            .AsNoTracking()
            .AnyAsync(o => o.Id == request.WorkOrderId, ct);

        if (!workOrderExists)
        {
            throw new WorkOrderNotFoundException(request.WorkOrderId);
        }

        var utcNow = _clock.UtcNow;
        var entity = OrderAttachment.Create(
            id: Guid.NewGuid(),
            workOrderId: request.WorkOrderId,
            clientAttachmentId: normalizedClientAttachmentId,
            fileName: request.FileName,
            contentType: request.ContentType,
            sizeBytes: request.SizeBytes,
            sha256Checksum: request.Sha256Checksum,
            storageUri: request.StorageUri,
            deviceId: request.DeviceId,
            capturedAtUtc: request.CapturedAtUtc ?? utcNow,
            uploadedAtUtc: utcNow);

        _dbContext.OrderAttachments.Add(entity);
        await _dbContext.SaveChangesAsync(ct);

        return new RegisterAttachmentResult(entity.ToDto(), Created: true);
    }

    public async Task<IReadOnlyList<OrderAttachmentDto>> GetByWorkOrderIdAsync(
        Guid workOrderId,
        CancellationToken ct = default)
    {
        if (workOrderId == Guid.Empty)
        {
            throw new DomainValidationException("WorkOrderId must be a valid non-empty GUID.");
        }

        var items = await _dbContext.OrderAttachments
            .AsNoTracking()
            .Where(a => a.WorkOrderId == workOrderId)
            .OrderByDescending(a => a.CapturedAtUtc)
            .ThenBy(a => a.Id)
            .ToListAsync(ct);

        return items.Select(a => a.ToDto()).ToList();
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _dbContext.OrderAttachments
            .FirstOrDefaultAsync(a => a.Id == id, ct);

        if (entity is null)
        {
            throw new AttachmentNotFoundException(id);
        }

        _dbContext.OrderAttachments.Remove(entity);
        await _dbContext.SaveChangesAsync(ct);
    }
}
