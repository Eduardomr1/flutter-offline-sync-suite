using FieldSync.Application.Abstractions;
using FieldSync.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSync.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFieldSyncInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var provider = configuration["Database:Provider"] ?? "SqlServer";

        services.AddDbContext<FieldSyncDbContext>(options =>
        {
            if (string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase))
            {
                var sqliteConnection = configuration.GetConnectionString("FieldSyncSqlite")
                    ?? "DataSource=fieldsync-dev.db";
                options.UseSqlite(sqliteConnection);
            }
            else
            {
                var sqlServerConnection = configuration.GetConnectionString("FieldSyncDb")
                    ?? "Server=(localdb)\\MSSQLLocalDB;Database=FieldSyncDb;Trusted_Connection=True;TrustServerCertificate=True;";
                options.UseSqlServer(sqlServerConnection, sql =>
                {
                    sql.MigrationsHistoryTable("__EFMigrationsHistory", "sync");
                    sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null);
                });
            }
        });

        services.AddScoped<IFieldSyncDbContext>(sp => sp.GetRequiredService<FieldSyncDbContext>());
        services.AddScoped<ISyncReadRepository, DapperSyncReadRepository>();
        services.AddScoped<ISyncConflictRepository, EfSyncConflictRepository>();
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();

        services.AddHealthChecks()
            .AddDbContextCheck<FieldSyncDbContext>("database");

        return services;
    }
}
