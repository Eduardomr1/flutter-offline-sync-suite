using FieldSync.Domain.Entities;

namespace FieldSync.Application.Contracts;

public sealed record RegisterAttachmentRequest(
    Guid WorkOrderId,
    string ClientAttachmentId,
    string FileName,
    string ContentType,
    long SizeBytes,
    string Sha256Checksum,
    string StorageUri,
    string DeviceId,
    DateTime? CapturedAtUtc = null);

public sealed record OrderAttachmentDto(
    Guid Id,
    Guid WorkOrderId,
    string ClientAttachmentId,
    string FileName,
    string ContentType,
    long SizeBytes,
    string Sha256Checksum,
    string StorageUri,
    string DeviceId,
    DateTime CapturedAtUtc,
    DateTime UploadedAtUtc);

public sealed record RegisterAttachmentResult(
    OrderAttachmentDto Attachment,
    bool Created);

public static class OrderAttachmentMappings
{
    public static OrderAttachmentDto ToDto(this OrderAttachment entity) =>
        new(
            Id: entity.Id,
            WorkOrderId: entity.WorkOrderId,
            ClientAttachmentId: entity.ClientAttachmentId,
            FileName: entity.FileName,
            ContentType: entity.ContentType,
            SizeBytes: entity.SizeBytes,
            Sha256Checksum: entity.Sha256Checksum,
            StorageUri: entity.StorageUri,
            DeviceId: entity.DeviceId,
            CapturedAtUtc: entity.CapturedAtUtc,
            UploadedAtUtc: entity.UploadedAtUtc);
}
