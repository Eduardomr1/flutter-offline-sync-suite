using FieldSync.Application.Abstractions;
using FieldSync.Application.Contracts;
using FieldSync.Domain.Entities;
using FieldSync.Domain.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FieldSync.Application.Services;

public interface IDeviceProfileService
{
    Task<DeviceSyncProfileDto> RecordHeartbeatAsync(DeviceHeartbeatRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<DeviceSyncProfileDto>> ListFleetAsync(DevicePlatform? platform = null, CancellationToken ct = default);
}

public sealed class DeviceProfileService : IDeviceProfileService
{
    private readonly IFieldSyncDbContext _dbContext;
    private readonly IDateTimeProvider _clock;
    private readonly IValidator<DeviceHeartbeatRequest> _heartbeatValidator;

    public DeviceProfileService(
        IFieldSyncDbContext dbContext,
        IDateTimeProvider clock,
        IValidator<DeviceHeartbeatRequest> heartbeatValidator)
    {
        _dbContext = dbContext;
        _clock = clock;
        _heartbeatValidator = heartbeatValidator;
    }

    public async Task<DeviceSyncProfileDto> RecordHeartbeatAsync(
        DeviceHeartbeatRequest request,
        CancellationToken ct = default)
    {
        await _heartbeatValidator.ValidateAndThrowAsync(request, ct);

        var normalizedDeviceId = request.DeviceId.Trim();
        var utcNow = _clock.UtcNow;

        var profile = await _dbContext.DeviceProfiles
            .FirstOrDefaultAsync(d => d.DeviceId == normalizedDeviceId, ct);

        if (profile is null)
        {
            profile = DeviceSyncProfile.Create(
                deviceId: normalizedDeviceId,
                platform: request.Platform,
                appVersion: request.AppVersion,
                pendingOutboxCount: request.PendingOutboxCount,
                totalSyncedMutations: request.TotalSyncedMutations,
                batteryPercent: request.BatteryPercent,
                lastHeartbeatAtUtc: utcNow);

            _dbContext.DeviceProfiles.Add(profile);
        }
        else
        {
            profile.RecordHeartbeat(
                platform: request.Platform,
                appVersion: request.AppVersion,
                pendingOutboxCount: request.PendingOutboxCount,
                totalSyncedMutations: request.TotalSyncedMutations,
                batteryPercent: request.BatteryPercent,
                heartbeatAtUtc: utcNow);
        }

        await _dbContext.SaveChangesAsync(ct);

        return profile.ToDto();
    }

    public async Task<IReadOnlyList<DeviceSyncProfileDto>> ListFleetAsync(
        DevicePlatform? platform = null,
        CancellationToken ct = default)
    {
        var query = _dbContext.DeviceProfiles.AsNoTracking();

        if (platform.HasValue)
        {
            query = query.Where(d => d.Platform == platform.Value);
        }

        var devices = await query
            .OrderByDescending(d => d.LastHeartbeatAtUtc)
            .ThenBy(d => d.DeviceId)
            .ToListAsync(ct);

        return devices.Select(d => d.ToDto()).ToList();
    }
}
