using FieldSync.Domain.Exceptions;

namespace FieldSync.Domain.Entities;

public sealed class OrderAttachment
{
    public const long MaxFileSizeBytes = 25L * 1024L * 1024L;

    private OrderAttachment()
    {
    }

    public Guid Id { get; private set; }
    public Guid WorkOrderId { get; private set; }
    public string ClientAttachmentId { get; private set; } = string.Empty;
    public string FileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public string Sha256Checksum { get; private set; } = string.Empty;
    public string StorageUri { get; private set; } = string.Empty;
    public string DeviceId { get; private set; } = string.Empty;
    public DateTime CapturedAtUtc { get; private set; }
    public DateTime UploadedAtUtc { get; private set; }

    public static bool IsValidSha256Hex(string? checksum)
    {
        if (string.IsNullOrWhiteSpace(checksum))
        {
            return false;
        }

        var trimmed = checksum.Trim();
        if (trimmed.Length != 64)
        {
            return false;
        }

        foreach (var ch in trimmed)
        {
            var isHex = (ch >= '0' && ch <= '9') ||
                        (ch >= 'a' && ch <= 'f') ||
                        (ch >= 'A' && ch <= 'F');
            if (!isHex)
            {
                return false;
            }
        }

        return true;
    }

    public static OrderAttachment Create(
        Guid id,
        Guid workOrderId,
        string clientAttachmentId,
        string fileName,
        string contentType,
        long sizeBytes,
        string sha256Checksum,
        string storageUri,
        string deviceId,
        DateTime capturedAtUtc,
        DateTime uploadedAtUtc)
    {
        if (workOrderId == Guid.Empty)
        {
            throw new DomainValidationException("WorkOrderId must be a valid non-empty GUID.");
        }

        if (string.IsNullOrWhiteSpace(clientAttachmentId))
        {
            throw new DomainValidationException("ClientAttachmentId is required for attachment idempotency.");
        }

        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new DomainValidationException("FileName is required.");
        }

        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new DomainValidationException("ContentType is required.");
        }

        if (sizeBytes <= 0 || sizeBytes > MaxFileSizeBytes)
        {
            throw new DomainValidationException(
                $"SizeBytes must be between 1 and {MaxFileSizeBytes} bytes.");
        }

        if (!IsValidSha256Hex(sha256Checksum))
        {
            throw new DomainValidationException(
                "Sha256Checksum must be a valid 64-character hexadecimal SHA-256 digest.");
        }

        if (string.IsNullOrWhiteSpace(storageUri))
        {
            throw new DomainValidationException("StorageUri is required.");
        }

        if (string.IsNullOrWhiteSpace(deviceId))
        {
            throw new DomainValidationException("DeviceId is required.");
        }

        return new OrderAttachment
        {
            Id = id == Guid.Empty ? Guid.NewGuid() : id,
            WorkOrderId = workOrderId,
            ClientAttachmentId = clientAttachmentId.Trim(),
            FileName = fileName.Trim(),
            ContentType = contentType.Trim().ToLowerInvariant(),
            SizeBytes = sizeBytes,
            Sha256Checksum = sha256Checksum.Trim().ToLowerInvariant(),
            StorageUri = storageUri.Trim(),
            DeviceId = deviceId.Trim(),
            CapturedAtUtc = EnsureUtc(capturedAtUtc),
            UploadedAtUtc = EnsureUtc(uploadedAtUtc)
        };
    }

    private static DateTime EnsureUtc(DateTime timestamp) =>
        timestamp.Kind == DateTimeKind.Utc
            ? timestamp
            : DateTime.SpecifyKind(timestamp, DateTimeKind.Utc);
}
