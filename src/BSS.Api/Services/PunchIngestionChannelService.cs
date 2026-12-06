using System.Threading.Channels;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using BSS.Domain.Options;
using Microsoft.Extensions.Options;

namespace BSS.Api.Services;

public sealed class PunchIngestionChannel
{
    private readonly Channel<PunchEventDto> _channel;

    public PunchIngestionChannel(IOptions<ScaleOptions> scale)
    {
        var capacity = Math.Max(1000, scale.Value.IngestionQueueCapacity);
        _channel = Channel.CreateBounded<PunchEventDto>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public async ValueTask EnqueueAsync(PunchEventDto punch, CancellationToken ct)
        => await _channel.Writer.WriteAsync(punch, ct);

    public IAsyncEnumerable<PunchEventDto> ReadAllAsync(CancellationToken ct)
        => _channel.Reader.ReadAllAsync(ct);

    public bool TryRead(out PunchEventDto? item)
        => _channel.Reader.TryRead(out item);

    public ValueTask<bool> WaitToReadAsync(CancellationToken ct)
        => _channel.Reader.WaitToReadAsync(ct);
}

public class PunchIngestionChannelWorker : BackgroundService
{
    private readonly PunchIngestionChannel _channel;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ScaleOptions _scale;
    private readonly ILogger<PunchIngestionChannelWorker> _logger;

    public PunchIngestionChannelWorker(
        PunchIngestionChannel channel,
        IServiceScopeFactory scopeFactory,
        IOptions<ScaleOptions> scale,
        ILogger<PunchIngestionChannelWorker> logger)
    {
        _channel = channel;
        _scopeFactory = scopeFactory;
        _scale = scale.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var maxBatch = Math.Max(100, _scale.BulkBatchSize);
        var buffer = new List<PunchEventDto>(maxBatch);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await _channel.WaitToReadAsync(stoppingToken))
                    break;

                buffer.Clear();
                while (buffer.Count < maxBatch && _channel.TryRead(out var punch))
                {
                    if (punch != null) buffer.Add(punch);
                }

                if (buffer.Count > 0)
                {
                    using var scope = _scopeFactory.CreateScope();
                    var ingest = scope.ServiceProvider.GetRequiredService<IAttendanceIngestionService>();
                    var res = await ingest.IngestBatchAsync(new PunchBatchRequest(buffer), stoppingToken);
                    _logger.LogInformation("Channel drained {Count} punches (Inserted={Inserted}, Duplicates={Dup}, QueuedSms={Sms}).",
                        buffer.Count, res.InsertedCount, res.DuplicateCount, res.QueuedSmsCount);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error draining punch ingestion channel.");
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
        }
    }
}
