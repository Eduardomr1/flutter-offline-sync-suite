using FieldSync.Application.Contracts;
using FieldSync.Domain.Entities;
using FluentValidation;

namespace FieldSync.Application.Validators;

public sealed class RegisterAttachmentRequestValidator : AbstractValidator<RegisterAttachmentRequest>
{
    public RegisterAttachmentRequestValidator()
    {
        RuleFor(x => x.WorkOrderId)
            .NotEmpty();

        RuleFor(x => x.ClientAttachmentId)
            .NotEmpty()
            .MaximumLength(128);

        RuleFor(x => x.FileName)
            .NotEmpty()
            .MaximumLength(260);

        RuleFor(x => x.ContentType)
            .NotEmpty()
            .MaximumLength(128)
            .Matches(@"^[a-zA-Z0-9.+_-]+/[a-zA-Z0-9.+_-]+$")
            .WithMessage("ContentType must be a valid MIME type (for example, 'image/jpeg' or 'application/pdf').");

        RuleFor(x => x.SizeBytes)
            .GreaterThan(0)
            .LessThanOrEqualTo(OrderAttachment.MaxFileSizeBytes)
            .WithMessage($"Attachment size must be between 1 byte and {OrderAttachment.MaxFileSizeBytes} bytes (25 MiB).");

        RuleFor(x => x.Sha256Checksum)
            .NotEmpty()
            .Must(OrderAttachment.IsValidSha256Hex)
            .WithMessage("Sha256Checksum must be a valid 64-character hexadecimal SHA-256 digest.");

        RuleFor(x => x.StorageUri)
            .NotEmpty()
            .MaximumLength(1000);

        RuleFor(x => x.DeviceId)
            .NotEmpty()
            .MaximumLength(100);
    }
}

public sealed class DeviceHeartbeatRequestValidator : AbstractValidator<DeviceHeartbeatRequest>
{
    public DeviceHeartbeatRequestValidator()
    {
        RuleFor(x => x.DeviceId)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.Platform)
            .IsInEnum();

        RuleFor(x => x.AppVersion)
            .NotEmpty()
            .MaximumLength(40);

        RuleFor(x => x.PendingOutboxCount)
            .GreaterThanOrEqualTo(0);

        RuleFor(x => x.TotalSyncedMutations)
            .GreaterThanOrEqualTo(0);

        RuleFor(x => x.BatteryPercent)
            .InclusiveBetween(0, 100)
            .When(x => x.BatteryPercent.HasValue);
    }
}
