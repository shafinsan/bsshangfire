using System.Net.NetworkInformation;
using BSS.Domain.Models;
using Microsoft.Extensions.Logging;
using zkemkeeper;

namespace BSS.DeviceAgent.x86.ZKTeco;

public sealed class ComZKTecoSessionFactory : IZKTecoSessionFactory
{
    private readonly ILoggerFactory _loggerFactory;

    public ComZKTecoSessionFactory(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
    }

    public IZKTecoDeviceSession CreateSession(int deviceId, string deviceIp, int defaultMachineNumber)
        => new ComZKTecoDeviceSession(deviceId, deviceIp, defaultMachineNumber, _loggerFactory.CreateLogger<ComZKTecoDeviceSession>());
}

public sealed class ComZKTecoDeviceSession : IZKTecoDeviceSession
{
    private readonly ILogger<ComZKTecoDeviceSession> _logger;
    private CZKEM? _sdk;
    private bool _eventsRegistered;

    public int DeviceId { get; }
    public string DeviceIp { get; }
    public int MachineNumber { get; private set; }
    public bool IsConnected { get; private set; }

    public event Action<PunchEventDto>? OnRealTimePunch;
    public event Action<int>? OnDisconnected;

    public ComZKTecoDeviceSession(int deviceId, string deviceIp, int defaultMachineNumber, ILogger<ComZKTecoDeviceSession> logger)
    {
        DeviceId = deviceId;
        DeviceIp = deviceIp;
        MachineNumber = defaultMachineNumber;
        _logger = logger;
    }

    public Task<bool> ConnectAsync(string ip, int port, CancellationToken ct)
    {
        return Task.Run(() =>
        {
            try
            {
                using var ping = new Ping();
                var reply = ping.Send(ip, 1000);
                if (reply.Status != IPStatus.Success)
                {
                    _logger.LogWarning("Device {DeviceId}@{Ip} unreachable via ping ({Status}).", DeviceId, ip, reply.Status);
                    IsConnected = false;
                    return false;
                }

                _sdk ??= new CZKEM();
                if (!_sdk.Connect_Net(ip, port))
                {
                    IsConnected = false;
                    return false;
                }

                if (_sdk.RegEvent(1, 65535) && !_eventsRegistered)
                {
                    _sdk.OnAttTransactionEx += HandleAttTransactionEx;
                    _sdk.OnDisConnected += HandleDisconnected;
                    _eventsRegistered = true;
                }

                int machNum = MachineNumber;
                if (_sdk.GetDeviceInfo(1, 2, ref machNum) && machNum > 0)
                    MachineNumber = machNum;

                _sdk.MachineNumber = MachineNumber;
                _sdk.SetDeviceTime(MachineNumber);
                IsConnected = true;
                _logger.LogInformation("Connected to ZKTeco device {DeviceId} (Machine={Machine}) at {Ip}:{Port}.", DeviceId, MachineNumber, ip, port);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "COM ZKTeco connection error for device {DeviceId}@{Ip}:{Port}", DeviceId, ip, port);
                IsConnected = false;
                return false;
            }
        }, ct);
    }

    public Task<bool> VerifyAliveAsync(CancellationToken ct)
    {
        return Task.Run(() =>
        {
            if (_sdk == null || !IsConnected) return false;
            try
            {
                int val = 0;
                // Real COM SDK call (not ICMP Ping only!) so dropped TCP sessions are detected
                var ok = _sdk.GetDeviceStatus(MachineNumber, 6, ref val);
                if (!ok) IsConnected = false;
                return ok;
            }
            catch
            {
                IsConnected = false;
                return false;
            }
        }, ct);
    }

    public Task<IReadOnlyList<PunchEventDto>> PullStoredLogsAsync(CancellationToken ct)
    {
        return Task.Run<IReadOnlyList<PunchEventDto>>(() =>
        {
            var list = new List<PunchEventDto>();
            if (_sdk == null || !IsConnected) return list;

            if (!_sdk.ReadAllGLogData(MachineNumber))
                return list;

            int workCode = 0;
            while (_sdk.SSR_GetGeneralLogData(
                MachineNumber,
                out string enrollStr,
                out int verifyMode,
                out int inOutMode,
                out int year,
                out int month,
                out int day,
                out int hour,
                out int minute,
                out int second,
                ref workCode))
            {
                if (int.TryParse(enrollStr, out var enrollNum))
                {
                    list.Add(new PunchEventDto(
                        MachineNumber,
                        enrollNum,
                        verifyMode,
                        inOutMode,
                        new DateTime(year, month, day),
                        new TimeSpan(hour, minute, second),
                        workCode,
                        "ZKTeco-GLog"));
                }
            }

            return list;
        }, ct);
    }

    public Task<bool> ClearLogsIfAllowedAsync(bool autoClearAllowed, CancellationToken ct)
    {
        if (!autoClearAllowed || _sdk == null || !IsConnected)
            return Task.FromResult(false);

        return Task.Run(() =>
        {
            var cleared = _sdk.ClearData(MachineNumber, 1);
            _logger.LogInformation("AutoClear device logs executed on Machine {Machine}: Result={Result}", MachineNumber, cleared);
            return cleared;
        }, ct);
    }

    private void HandleAttTransactionEx(string enrollNumber, int isInValid, int attState, int verifyMethod, int year, int month, int day, int hour, int minute, int second, int workCode)
    {
        if (int.TryParse(enrollNumber, out var enrollNum))
        {
            OnRealTimePunch?.Invoke(new PunchEventDto(
                MachineNumber,
                enrollNum,
                verifyMethod,
                attState,
                new DateTime(year, month, day),
                new TimeSpan(hour, minute, second),
                workCode,
                "ZKTeco-RealTime"));
        }
    }

    private void HandleDisconnected()
    {
        IsConnected = false;
        OnDisconnected?.Invoke(DeviceId);
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            if (_sdk != null)
            {
                if (_eventsRegistered)
                {
                    _sdk.OnAttTransactionEx -= HandleAttTransactionEx;
                    _sdk.OnDisConnected -= HandleDisconnected;
                    _eventsRegistered = false;
                }
                _sdk.Disconnect();
            }
        }
        catch
        {
        }
        return ValueTask.CompletedTask;
    }
}
