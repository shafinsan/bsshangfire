using BSS.Domain.Interfaces;
using BSS.Domain.Models;

namespace BSS.Business.Services;

public class DeviceManagementService : IDeviceManagementService
{
    private readonly IDeviceRepository _deviceRepo;
    private readonly ISettingsService _settings;

    public DeviceManagementService(IDeviceRepository deviceRepo, ISettingsService settings)
    {
        _deviceRepo = deviceRepo;
        _settings = settings;
    }

    public async Task<IReadOnlyList<DeviceRuntimeConfigDto>> GetDevicesWithRuntimeConfigAsync(bool activeOnly = false, CancellationToken ct = default)
    {
        var devices = await _deviceRepo.GetAllDevicesAsync(activeOnly, ct);
        var pingInterval = await _settings.GetIntSettingAsync("DeviceAgent:PingIntervalSeconds", 1800, ct);
        var retryLimit = await _settings.GetIntSettingAsync("DeviceAgent:ReconnectRetryLimit", 20, ct);
        var retryDelay = await _settings.GetIntSettingAsync("DeviceAgent:ReconnectDelaySeconds", 120, ct);
        var autoClear = await _settings.GetBoolSettingAsync("DeviceAgent:AutoClearDeviceLogsAfterVerifiedSync", false, ct);
        var winStart = await _settings.GetSettingValueAsync("DeviceAgent:DailyWindowStart", "07:40", ct);
        var winEnd = await _settings.GetSettingValueAsync("DeviceAgent:DailyWindowEnd", "20:00", ct);

        return devices.Select(d => new DeviceRuntimeConfigDto(
            d.DeviceId,
            d.DeviceName,
            d.DeviceIp,
            d.DevicePort,
            d.DeviceMachineNumber,
            d.Status,
            pingInterval,
            retryLimit,
            retryDelay,
            autoClear,
            winStart,
            winEnd)).ToList();
    }

    public async Task<DeviceRuntimeConfigDto> UpsertDeviceAsync(int? deviceId, UpsertDeviceRequest request, string actor, CancellationToken ct = default)
    {
        var saved = await _deviceRepo.UpsertDeviceAsync(deviceId, request, actor, ct);
        var pingInterval = await _settings.GetIntSettingAsync("DeviceAgent:PingIntervalSeconds", 1800, ct);
        var retryLimit = await _settings.GetIntSettingAsync("DeviceAgent:ReconnectRetryLimit", 20, ct);
        var retryDelay = await _settings.GetIntSettingAsync("DeviceAgent:ReconnectDelaySeconds", 120, ct);
        var autoClear = await _settings.GetBoolSettingAsync("DeviceAgent:AutoClearDeviceLogsAfterVerifiedSync", false, ct);
        var winStart = await _settings.GetSettingValueAsync("DeviceAgent:DailyWindowStart", "07:40", ct);
        var winEnd = await _settings.GetSettingValueAsync("DeviceAgent:DailyWindowEnd", "20:00", ct);

        return new DeviceRuntimeConfigDto(
            saved.DeviceId,
            saved.DeviceName,
            saved.DeviceIp,
            saved.DevicePort,
            saved.DeviceMachineNumber,
            saved.Status,
            pingInterval,
            retryLimit,
            retryDelay,
            autoClear,
            winStart,
            winEnd);
    }

    public Task MarkDeviceSyncedAsync(int deviceId, CancellationToken ct = default)
        => _deviceRepo.UpdateLastSyncedAsync(deviceId, DateTime.UtcNow, ct);
}
