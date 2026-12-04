using FieldSync.Application.Services;
using FieldSync.Application.Validators;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSync.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddFieldSyncApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<SyncPushRequestValidator>();
        services.AddScoped<ISyncService, SyncService>();
        services.AddScoped<IWorkOrderService, WorkOrderService>();
        services.AddScoped<IAttachmentService, AttachmentService>();
        services.AddScoped<IDeviceProfileService, DeviceProfileService>();
        services.AddScoped<ISyncConflictService, SyncConflictService>();
        return services;
    }
}
