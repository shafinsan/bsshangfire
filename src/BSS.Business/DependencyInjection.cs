using BSS.Business.Services;
using BSS.Business.Services.Sms;
using BSS.Domain.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace BSS.Business;

public static class DependencyInjection
{
    public static IServiceCollection AddBusinessLayer(this IServiceCollection services)
    {
        services.AddHttpClient("SmsGateway");

        services.AddScoped<ITemplateRenderer, TemplateRenderer>();
        services.AddScoped<ICsvExportService, CsvExportService>();

        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IDeviceManagementService, DeviceManagementService>();

        services.AddScoped<ISmsGatewayStrategy, AlphaNetGatewayStrategy>();
        services.AddScoped<ISmsGatewayStrategy, SslWirelessGatewayStrategy>();
        services.AddScoped<ISmsGatewayStrategy, RtComGatewayStrategy>();
        services.AddScoped<ISmsGatewayStrategy, UserBasedGatewayStrategy>();
        services.AddScoped<ISmsNotificationService, SmsNotificationService>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddScoped<INotificationTestService, NotificationTestService>();

        services.AddScoped<IAttendanceIngestionService, AttendanceIngestionService>();
        services.AddScoped<IAttendanceReconciliationService, AttendanceReconciliationService>();
        services.AddScoped<ICollectionReportService, CollectionReportService>();
        services.AddScoped<IDueAlertService, DueAlertService>();
        services.AddScoped<IDueListReportService, DueListReportService>();
        services.AddScoped<IOutboxProcessorService, OutboxProcessorService>();
        services.AddScoped<IDashboardService, DashboardService>();

        return services;
    }
}
