using BSS.DataAccess.Repositories;
using BSS.Domain.Interfaces;
using BSS.Domain.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BSS.DataAccess;

public static class DependencyInjection
{
    public static IServiceCollection AddDataAccessLayer(this IServiceCollection services)
    {
        services.AddDbContextPool<BssDbContext>((sp, options) =>
        {
            var dbOpts = sp.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            options.UseSqlServer(dbOpts.BssMvc, sql =>
            {
                sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null);
                sql.CommandTimeout(120);
            });
        }, poolSize: 128);

        services.AddScoped<IDbInitializer, DbInitializer>();
        services.AddScoped<ISettingsRepository, SettingsRepository>();
        services.AddScoped<IDeviceRepository, DeviceRepository>();
        services.AddScoped<IAttendanceRepository, AttendanceRepository>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();
        services.AddScoped<IDueRepository, DueRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();

        return services;
    }
}
