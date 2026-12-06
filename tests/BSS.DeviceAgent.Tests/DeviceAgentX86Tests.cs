using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BSS.DeviceAgent.x86.Services;
using BSS.DeviceAgent.x86.ZKTeco;
using BSS.Domain.Models;
using BSS.Domain.Options;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace BSS.DeviceAgent.Tests;

public class DeviceAgentX86Tests
{
    [Fact]
    public void ProcessArchitecture_RunsIn32BitX86_AndLoadsComInteropAssembly()
    {
        Environment.Is64BitProcess.Should().BeFalse("BSS.DeviceAgent.x86 must run in 32-bit x86 mode for ZKTeco COM SDK.");
        var factory = new ComZKTecoSessionFactory(NullLoggerFactory.Instance);
        var session = factory.CreateSession(1, "127.0.0.1", 1);
        session.Should().NotBeNull();
        session.DeviceId.Should().Be(1);
    }

    [Fact]
    public async Task SqlitePunchBuffer_DeduplicatesAndTracksSyncStateSafely()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"bss-sqlite-test-{Guid.NewGuid():N}");
        var dbPath = Path.Combine(tempDir, "punches.db");
        try
        {
            var buffer = new SqlitePunchBuffer(dbPath);
            await buffer.InitializeAsync();

            var d = new DateTime(2026, 12, 2);
            var punches = new[]
            {
                new PunchEventDto(1, 22001001, 1, 0, d, new TimeSpan(8, 30, 0), 0, "ZKTeco-GLog"),
                new PunchEventDto(1, 22001001, 1, 0, d, new TimeSpan(8, 30, 0), 0, "ZKTeco-GLog"), // duplicate in same batch
                new PunchEventDto(1, 11002002, 15, 0, d, new TimeSpan(8, 31, 5), 0, "ZKTeco-RealTime")
            };

            var inserted1 = await buffer.EnqueueAsync(punches);
            inserted1.Should().Be(2);

            // Second enqueue of same punch must be ignored (UNIQUE constraint)
            var inserted2 = await buffer.EnqueueAsync([punches[0]]);
            inserted2.Should().Be(0);

            var pending = await buffer.GetPendingBatchAsync(50);
            pending.Should().HaveCount(2);
            pending.Select(p => p.Punch.EnrollmentNumber).Should().ContainInOrder(22001001, 11002002);

            await buffer.MarkSyncedAsync([pending[0].Id]);
            var remaining = await buffer.GetPendingBatchAsync(50);
            remaining.Should().ContainSingle();
            remaining[0].Punch.EnrollmentNumber.Should().Be(11002002);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task DeviceAgentWorker_BuffersWhileApiOffline_ThenFlushesWithAgentKey_WithoutClearingLogs()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"bss-worker-test-{Guid.NewGuid():N}");
        var dbPath = Path.Combine(tempDir, "worker.db");
        try
        {
            var buffer = new SqlitePunchBuffer(dbPath);
            var session = Substitute.For<IZKTecoDeviceSession>();
            session.DeviceId.Returns(7);
            session.MachineNumber.Returns(7);
            session.VerifyAliveAsync(Arg.Any<CancellationToken>()).Returns(true);
            session.PullStoredLogsAsync(Arg.Any<CancellationToken>()).Returns([
                new PunchEventDto(7, 22005555, 1, 0, new DateTime(2026, 12, 2), new TimeSpan(9, 0, 0), 0, "ZKTeco-GLog"),
                new PunchEventDto(7, 22005556, 1, 0, new DateTime(2026, 12, 2), new TimeSpan(9, 1, 0), 0, "ZKTeco-GLog")
            ]);

            var sessionFactory = Substitute.For<IZKTecoSessionFactory>();
            sessionFactory.CreateSession(7, "192.168.1.99", 7).Returns(session);

            bool apiOnline = false;
            string? capturedAgentKey = null;
            int postedPunches = 0;

            var handler = new StubHttpMessageHandler(async (req, _) =>
            {
                if (req.RequestUri!.AbsolutePath.EndsWith("/api/devices/agent-config", StringComparison.Ordinal))
                {
                    var cfgs = new[]
                    {
                        new DeviceRuntimeConfigDto(
                            7, "Gate 1", "192.168.1.99", "4370", "7", true,
                            1800, 20, 120, false, "00:00", "00:00") // 00:00..00:00 always active
                    };
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = JsonContent.Create(cfgs)
                    };
                }

                if (req.RequestUri!.AbsolutePath.EndsWith("/api/attendance/ingest-batch", StringComparison.Ordinal))
                {
                    if (!apiOnline)
                        return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

                    if (req.Headers.TryGetValues("X-Agent-Key", out var keys))
                        capturedAgentKey = keys.FirstOrDefault();

                    var batch = await req.Content!.ReadFromJsonAsync<PunchBatchRequest>();
                    postedPunches += batch?.Punches.Count ?? 0;

                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = JsonContent.Create(new PunchBatchResponse(batch!.Punches.Count, batch.Punches.Count, 0, 0))
                    };
                }

                if (req.RequestUri!.AbsolutePath.Contains("/mark-synced", StringComparison.Ordinal))
                    return new HttpResponseMessage(HttpStatusCode.OK);

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });

            var httpClientFactory = Substitute.For<IHttpClientFactory>();
            httpClientFactory.CreateClient("BssApi").Returns(_ => new HttpClient(handler, disposeHandler: false));

            var optsMonitor = Substitute.For<IOptionsMonitor<DeviceAgentOptions>>();
            optsMonitor.CurrentValue.Returns(new DeviceAgentOptions
            {
                ApiBaseUrl = "http://localhost:5999",
                AgentApiKey = "unit-agent-key-123",
                LocalBufferDbPath = dbPath,
                FlushBatchSize = 500,
                FlushIntervalSeconds = 2,
                DevicePollIntervalSeconds = 15
            });

            var worker = new DeviceAgentWorker(
                httpClientFactory,
                buffer,
                sessionFactory,
                optsMonitor,
                NullLogger<DeviceAgentWorker>.Instance);

            await buffer.InitializeAsync();
            using var cts = new CancellationTokenSource();
            await worker.StartAsync(cts.Token);

            // Wait until offline device pull buffers 2 rows while API is 503 offline
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline)
            {
                var pending = await buffer.GetPendingBatchAsync(50);
                if (pending.Count == 2) break;
                await Task.Delay(150);
            }

            var bufferedOffline = await buffer.GetPendingBatchAsync(50);
            bufferedOffline.Should().HaveCount(2);

            // Bring API online and wait up to 8s for flush loop to drain SQLite buffer
            apiOnline = true;
            var flushDeadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < flushDeadline)
            {
                var pending = await buffer.GetPendingBatchAsync(50);
                if (pending.Count == 0 && postedPunches >= 2) break;
                await Task.Delay(150);
            }

            await cts.CancelAsync();
            await worker.StopAsync(CancellationToken.None);
            worker.Dispose();

            capturedAgentKey.Should().Be("unit-agent-key-123");
            postedPunches.Should().BeGreaterThanOrEqualTo(2);
            (await buffer.GetPendingBatchAsync(50)).Should().BeEmpty();
            await session.DidNotReceive().ClearLogsIfAllowedAsync(true, Arg.Any<CancellationToken>());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            for (int i = 0; i < 5 && Directory.Exists(tempDir); i++)
            {
                try { Directory.Delete(tempDir, recursive: true); }
                catch (IOException) { await Task.Delay(100); }
            }
        }
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
            => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _responder(request, cancellationToken);
    }
}
