using FieldSync.Application.Contracts;
using FieldSync.Application.Validators;
using FieldSync.Domain.Entities;
using FieldSync.Domain.Enums;
using FieldSync.Domain.Exceptions;
using FluentAssertions;

namespace FieldSync.UnitTests.Domain;

public sealed class AttachmentAndDeviceTests
{
    private const string ValidSha256 = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Fact]
    public void OrderAttachment_Create_NormalizesSha256AndEnforcesInvariants()
    {
        var captured = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var uploaded = captured.AddMinutes(5);

        var attachment = OrderAttachment.Create(
            id: Guid.NewGuid(),
            workOrderId: Guid.NewGuid(),
            clientAttachmentId: "att-unit-001",
            fileName: "meter_reading.jpg",
            contentType: "image/jpeg",
            sizeBytes: 128_000,
            sha256Checksum: ValidSha256.ToUpperInvariant(),
            storageUri: "s3://fieldsync/meter_reading.jpg",
            deviceId: "android-tablet-01",
            capturedAtUtc: captured,
            uploadedAtUtc: uploaded);

        attachment.Sha256Checksum.Should().Be(ValidSha256);
        attachment.ClientAttachmentId.Should().Be("att-unit-001");
        attachment.SizeBytes.Should().Be(128_000);
    }

    [Fact]
    public void OrderAttachment_InvalidChecksum_ThrowsDomainValidationException()
    {
        var act = () => OrderAttachment.Create(
            id: Guid.NewGuid(),
            workOrderId: Guid.NewGuid(),
            clientAttachmentId: "att-bad-001",
            fileName: "broken.png",
            contentType: "image/png",
            sizeBytes: 1024,
            sha256Checksum: "short-hash",
            storageUri: "s3://fieldsync/broken.png",
            deviceId: "android-tablet-01",
            capturedAtUtc: DateTime.UtcNow,
            uploadedAtUtc: DateTime.UtcNow);

        act.Should().Throw<DomainValidationException>();
    }

    [Fact]
    public void DeviceSyncProfile_RecordHeartbeat_UpdatesMetricsCleanly()
    {
        var firstBeat = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var secondBeat = firstBeat.AddMinutes(10);

        var profile = DeviceSyncProfile.Create("field-ipad-04", DevicePlatform.iOS, "1.0.0", 5, 12, 84, firstBeat);
        profile.RecordHeartbeat(DevicePlatform.iOS, "1.1.0", 0, 17, 79, secondBeat);

        profile.AppVersion.Should().Be("1.1.0");
        profile.PendingOutboxCount.Should().Be(0);
        profile.TotalSyncedMutations.Should().Be(17);
        profile.BatteryPercent.Should().Be(79);
        profile.LastHeartbeatAtUtc.Should().Be(secondBeat);
    }

    [Fact]
    public void Validators_RejectInvalidSha256AndOutOfRangeBattery()
    {
        var attachValidator = new RegisterAttachmentRequestValidator();
        var badAttach = attachValidator.Validate(new RegisterAttachmentRequest(
            Guid.NewGuid(), "att-1", "photo.jpg", "image/jpeg", 0, "xyz", "invalid-uri", ""));
        badAttach.IsValid.Should().BeFalse();

        var deviceValidator = new DeviceHeartbeatRequestValidator();
        var badHeartbeat = deviceValidator.Validate(new DeviceHeartbeatRequest(
            "dev-1", DevicePlatform.Android, "1.1.0", -2, -5, 150));
        badHeartbeat.IsValid.Should().BeFalse();
    }
}
