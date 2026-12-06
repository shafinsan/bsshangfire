using BSS.Domain.Models;

namespace BSS.DeviceAgent.x86.ZKTeco;

public interface IZKTecoDeviceSession : IAsyncDisposable
{
    int DeviceId { get; }
    int MachineNumber { get; }
    bool IsConnected { get; }
    event Action<PunchEventDto>? OnRealTimePunch;
    event Action<int>? OnDisconnected;

    Task<bool> ConnectAsync(string ip, int port, CancellationToken ct);
    Task<bool> VerifyAliveAsync(CancellationToken ct);
    Task<IReadOnlyList<PunchEventDto>> PullStoredLogsAsync(CancellationToken ct);
    Task<bool> ClearLogsIfAllowedAsync(bool autoClearAllowed, CancellationToken ct);
}

public interface IZKTecoSessionFactory
{
    IZKTecoDeviceSession CreateSession(int deviceId, string deviceIp, int defaultMachineNumber);
}
