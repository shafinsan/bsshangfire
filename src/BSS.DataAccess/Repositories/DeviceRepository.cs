using System.Text.Json;
using BSS.Domain.Entities;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using Microsoft.EntityFrameworkCore;

namespace BSS.DataAccess.Repositories;

public class DeviceRepository : IDeviceRepository
{
    private readonly BssDbContext _db;

    public DeviceRepository(BssDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<BssAttendanceDevice>> GetAllDevicesAsync(bool activeOnly = false, CancellationToken ct = default)
    {
        var query = _db.AttendanceDevices.AsNoTracking();
        if (activeOnly)
            query = query.Where(d => d.Status);
        return await query.OrderBy(d => d.DeviceId).ToListAsync(ct);
    }

    public async Task<BssAttendanceDevice?> GetByIdAsync(int deviceId, CancellationToken ct = default)
        => await _db.AttendanceDevices.AsNoTracking().FirstOrDefaultAsync(d => d.DeviceId == deviceId, ct);

    public async Task<BssAttendanceDevice> UpsertDeviceAsync(int? deviceId, UpsertDeviceRequest request, string actor, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow.Date;
        BssAttendanceDevice? entity = deviceId.HasValue
            ? await _db.AttendanceDevices.FirstOrDefaultAsync(d => d.DeviceId == deviceId.Value, ct)
            : null;

        if (entity == null)
        {
            entity = new BssAttendanceDevice
            {
                DeviceName = request.DeviceName.Trim(),
                DeviceIp = request.DeviceIp.Trim(),
                DevicePort = request.DevicePort.Trim(),
                DeviceSerial = request.DeviceSerial.Trim(),
                DeviceMachineNumber = request.DeviceMachineNumber?.Trim(),
                DeviceProductCode = request.DeviceProductCode?.Trim(),
                Status = request.Status,
                DeviceAddedDate = now
            };
            _db.AttendanceDevices.Add(entity);
        }
        else
        {
            entity.DeviceName = request.DeviceName.Trim();
            entity.DeviceIp = request.DeviceIp.Trim();
            entity.DevicePort = request.DevicePort.Trim();
            if (!string.IsNullOrWhiteSpace(request.DeviceSerial))
                entity.DeviceSerial = request.DeviceSerial.Trim();
            entity.DeviceMachineNumber = request.DeviceMachineNumber?.Trim();
            if (request.DeviceProductCode != null)
                entity.DeviceProductCode = request.DeviceProductCode.Trim();
            entity.Status = request.Status;
            entity.DeviceUpdateDate = now;
        }

        _db.AuditTrails.Add(new AuditTrail
        {
            Actor = actor,
            Action = deviceId.HasValue ? "UpdateDevice" : "CreateDevice",
            EntityName = "BSS_ATTENDANCE_DEVICES",
            EntityKey = request.DeviceIp,
            NewValueJson = JsonSerializer.Serialize(request),
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task UpdateLastSyncedAsync(int deviceId, DateTime syncedAt, CancellationToken ct = default)
    {
        await _db.AttendanceDevices
            .Where(d => d.DeviceId == deviceId)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.DeviceLastSynced, syncedAt.Date), ct);
    }
}
