using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using BSS.Domain.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BSS.DataAccess.Repositories;

public class OutboxRepository : IOutboxRepository
{
    private readonly BssDbContext _db;
    private readonly ScaleOptions _scale;

    public OutboxRepository(BssDbContext db, IOptions<ScaleOptions> scale)
    {
        _db = db;
        _scale = scale.Value;
    }

    public async Task<long> EnqueueAsync(NotificationOutbox item, CancellationToken ct = default)
    {
        var existing = await _db.NotificationOutboxes
            .AsNoTracking()
            .Where(x => x.IdempotencyKey == item.IdempotencyKey &&
                        (x.Status == OutboxStatus.Pending || x.Status == OutboxStatus.Processing || x.Status == OutboxStatus.Sent || x.Status == OutboxStatus.DryRun))
            .Select(x => (long?)x.OutboxId)
            .FirstOrDefaultAsync(ct);

        if (existing.HasValue)
            return existing.Value;

        _db.NotificationOutboxes.Add(item);
        await _db.SaveChangesAsync(ct);
        return item.OutboxId;
    }

    public async Task<IReadOnlyList<NotificationOutbox>> DequeuePendingBatchAsync(int batchSize, DateTime utcNow, CancellationToken ct = default)
    {
        var items = await _db.NotificationOutboxes
            .Where(x => (x.Status == OutboxStatus.Pending || x.Status == OutboxStatus.Failed) &&
                        x.RetryCount < x.MaxRetries &&
                        (x.NextRetryAt == null || x.NextRetryAt <= utcNow))
            .OrderBy(x => x.OutboxId)
            .Take(batchSize)
            .ToListAsync(ct);

        foreach (var item in items)
            item.Status = OutboxStatus.Processing;

        if (items.Count > 0)
            await _db.SaveChangesAsync(ct);

        return items;
    }

    public async Task MarkCompletedAsync(long outboxId, OutboxStatus status, string? lastError, DateTime? nextRetryAt, CancellationToken ct = default)
    {
        var entity = await _db.NotificationOutboxes.FirstOrDefaultAsync(x => x.OutboxId == outboxId, ct);
        if (entity == null) return;

        entity.Status = status;
        entity.LastError = lastError;
        entity.ProcessedAt = DateTime.UtcNow;
        if (status == OutboxStatus.Failed)
        {
            entity.RetryCount += 1;
            entity.NextRetryAt = nextRetryAt;
        }
        else if (status == OutboxStatus.Pending)
        {
            entity.NextRetryAt = nextRetryAt;
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<OutboxItemDto>> GetOutboxItemsAsync(OutboxStatus? status, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, _scale.MaxPageSize);

        var query = _db.NotificationOutboxes.AsNoTracking();
        if (status.HasValue)
            query = query.Where(x => x.Status == status.Value);

        var ordered = query.OrderByDescending(x => x.OutboxId);
        var total = await ordered.LongCountAsync(ct);
        var items = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new OutboxItemDto(
                x.OutboxId,
                x.Channel.ToString(),
                x.Recipient,
                x.Subject,
                x.Body,
                x.Status.ToString(),
                x.RetryCount,
                x.MaxRetries,
                x.LastError,
                x.CreatedAt,
                x.ProcessedAt))
            .ToListAsync(ct);

        return new PagedResult<OutboxItemDto>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize));
    }

    public async Task<(long Pending, long Failed)> GetOutboxCountsAsync(CancellationToken ct = default)
    {
        var pending = await _db.NotificationOutboxes.AsNoTracking().LongCountAsync(x => x.Status == OutboxStatus.Pending || x.Status == OutboxStatus.Processing, ct);
        var failed = await _db.NotificationOutboxes.AsNoTracking().LongCountAsync(x => x.Status == OutboxStatus.Failed, ct);
        return (pending, failed);
    }

    public async Task<bool> HasSucceededJobExecutionAsync(string idempotencyKey, CancellationToken ct = default)
        => await _db.JobExecutionLogs.AsNoTracking()
            .AnyAsync(x => x.IdempotencyKey == idempotencyKey &&
                           (x.Status == JobExecutionStatus.Succeeded || x.Status == JobExecutionStatus.PartialSuccess), ct);

    public async Task<long> StartJobExecutionAsync(JobExecutionLog log, CancellationToken ct = default)
    {
        _db.JobExecutionLogs.Add(log);
        await _db.SaveChangesAsync(ct);
        return log.ExecutionId;
    }

    public async Task CompleteJobExecutionAsync(long executionId, JobExecutionStatus status, int total, int success, int failed, int skipped, string? summaryJson, string? errorDetails, CancellationToken ct = default)
    {
        var entity = await _db.JobExecutionLogs.FirstOrDefaultAsync(x => x.ExecutionId == executionId, ct);
        if (entity == null) return;

        entity.Status = status;
        entity.CompletedAt = DateTime.UtcNow;
        entity.TotalProcessed = total;
        entity.SuccessCount = success;
        entity.FailedCount = failed;
        entity.SkippedCount = skipped;
        entity.SummaryJson = summaryJson;
        entity.ErrorDetails = errorDetails;

        await _db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<JobExecutionDto>> GetJobExecutionsAsync(string? jobKey, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, _scale.MaxPageSize);

        var query = _db.JobExecutionLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(jobKey))
            query = query.Where(x => x.JobKey == jobKey);

        var ordered = query.OrderByDescending(x => x.ExecutionId);
        var total = await ordered.LongCountAsync(ct);
        var items = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new JobExecutionDto(
                x.ExecutionId,
                x.JobKey,
                x.TriggerSource,
                x.Status.ToString(),
                x.StartedAt,
                x.CompletedAt,
                x.TotalProcessed,
                x.SuccessCount,
                x.FailedCount,
                x.SkippedCount,
                x.ErrorDetails,
                x.SummaryJson))
            .ToListAsync(ct);

        return new PagedResult<JobExecutionDto>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize));
    }
}
