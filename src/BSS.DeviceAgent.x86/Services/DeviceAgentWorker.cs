using System.Collections.Concurrent;
using System.Net.Http.Json;
using BSS.DeviceAgent.x86.ZKTeco;
using BSS.Domain.Models;
using BSS.Domain.Options;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BSS.DeviceAgent.x86.Services;

public class DeviceAgentWorker : BackgroundService
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly SqlitePunchBuffer _buffer;
    private readonly IZKTecoSessionFactory _sessionFactory;
    private readonly IOptionsMonitor<DeviceAgentOptions> _agentOpts;
    private readonly ILogger<DeviceAgentWorker> _logger;
    private readonly ConcurrentDictionary<int, IZKTecoDeviceSession> _sessions = new();

    public DeviceAgentWorker(
        IHttpClientFactory httpFactory,
        SqlitePunchBuffer buffer,
        IZKTecoSessionFactory sessionFactory,
        IOptionsMonitor<DeviceAgentOptions> agentOpts,
        ILogger<DeviceAgentWorker> logger)
    {
        _httpFactory = httpFactory;
        _buffer = buffer;
        _sessionFactory = sessionFactory;
        _agentOpts = agentOpts;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _buffer.InitializeAsync(stoppingToken);
        _logger.LogInformation("BSS x86 DeviceAgent started (API={ApiUrl}).", _agentOpts.CurrentValue.ApiBaseUrl);

        var flushTask = RunFlushLoopAsync(stoppingToken);
        var deviceTask = RunDeviceLoopAsync(stoppingToken);

        await Task.WhenAll(flushTask, deviceTask);
    }

    private async Task RunFlushLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var opts = _agentOpts.CurrentValue;
            try
            {
                var batch = await _buffer.GetPendingBatchAsync(Math.Max(50, opts.FlushBatchSize), ct);
                if (batch.Count > 0)
                {
                    using var client = CreateApiClient(opts);
                    var payload = new PunchBatchRequest(batch.Select(b => b.Punch).ToList());
                    using var resp = await client.PostAsJsonAsync("api/attendance/ingest-batch", payload, ct);
                    if (resp.IsSuccessStatusCode)
                    {
                        await _buffer.MarkSyncedAsync(batch.Select(b => b.Id).ToList(), ct);
                        _logger.LogInformation("Flushed {Count} buffered punches to BSS.Api.", batch.Count);
                        continue; // drain immediately if more buffered
                    }

                    _logger.LogWarning("Failed to flush punches to BSS.Api: HTTP {StatusCode}", resp.StatusCode);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Offline or API unreachable while flushing SQLite punch buffer; retaining locally.");
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Max(2, opts.FlushIntervalSeconds)), ct);
        }
    }

    private async Task RunDeviceLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var opts = _agentOpts.CurrentValue;
            try
            {
                var devices = await FetchDeviceConfigsAsync(opts, ct);
                foreach (var cfg in devices)
                {
                    if (!int.TryParse(cfg.DevicePort, out var port))
                    {
                        _logger.LogWarning("Invalid port '{Port}' for device {Id} ({Name}).", cfg.DevicePort, cfg.DeviceId, cfg.DeviceName);
                        continue;
                    }

                    if (!IsWithinDailyWindow(cfg.DailyWindowStart, cfg.DailyWindowEnd))
                        continue;

                    int defaultMach = int.TryParse(cfg.DeviceMachineNumber, out var m) ? m : cfg.DeviceId;
                    var session = _sessions.GetOrAdd(cfg.DeviceId, _id =>
                    {
                        var s = _sessionFactory.CreateSession(cfg.DeviceId, cfg.DeviceIp, defaultMach);
                        s.OnRealTimePunch += punch => _ = _buffer.EnqueueAsync([punch], CancellationToken.None);
                        s.OnDisconnected += devId => _logger.LogWarning("Device {DeviceId} disconnected event fired.", devId);
                        return s;
                    });

                    var alive = await session.VerifyAliveAsync(ct);
                    if (!alive)
                    {
                        var connected = await session.ConnectAsync(cfg.DeviceIp, port, ct);
                        if (!connected) continue;
                    }

                    var stored = await session.PullStoredLogsAsync(ct);
                    if (stored.Count > 0)
                    {
                        var bufferedCount = await _buffer.EnqueueAsync(stored, ct);
                        _logger.LogInformation("Buffered {Buffered}/{Total} stored logs from device {DeviceId}.", bufferedCount, stored.Count, cfg.DeviceId);

                        // NEVER clear logs unless explicitly allowed in settings AND safely stored in SQLite
                        if (cfg.AutoClearDeviceLogsAfterVerifiedSync)
                        {
                            await session.ClearLogsIfAllowedAsync(true, ct);
                        }

                        await MarkDeviceSyncedAsync(opts, cfg.DeviceId, ct);
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in ZKTeco device polling loop.");
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Max(15, opts.DevicePollIntervalSeconds)), ct);
        }
    }

    private async Task<IReadOnlyList<DeviceRuntimeConfigDto>> FetchDeviceConfigsAsync(DeviceAgentOptions opts, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(opts.ApiBaseUrl)) return [];
        using var client = CreateApiClient(opts);
        return await client.GetFromJsonAsync<List<DeviceRuntimeConfigDto>>("api/devices/agent-config", ct) ?? [];
    }

    private async Task MarkDeviceSyncedAsync(DeviceAgentOptions opts, int deviceId, CancellationToken ct)
    {
        try
        {
            using var client = CreateApiClient(opts);
            await client.PostAsync($"api/devices/{deviceId}/mark-synced", null, ct);
        }
        catch
        {
        }
    }

    private HttpClient CreateApiClient(DeviceAgentOptions opts)
    {
        var client = _httpFactory.CreateClient("BssApi");
        client.BaseAddress = new Uri(opts.ApiBaseUrl.TrimEnd('/') + "/");
        if (!string.IsNullOrWhiteSpace(opts.AgentApiKey))
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-Agent-Key", opts.AgentApiKey);
        return client;
    }

    private static bool IsWithinDailyWindow(string startHm, string endHm)
    {
        if (!TimeSpan.TryParse(startHm, out var start) || !TimeSpan.TryParse(endHm, out var end))
            return true;
        if (start == end) return true;
        var now = DateTime.Now.TimeOfDay;
        return start < end ? (now >= start && now <= end) : (now >= start || now <= end);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        foreach (var session in _sessions.Values)
            await session.DisposeAsync();
        await base.StopAsync(cancellationToken);
    }
}
