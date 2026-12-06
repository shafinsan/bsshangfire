import { useEffect, useState } from 'react';
import { Cpu, Pencil, Play, Plus, RefreshCw, Save, X } from 'lucide-react';
import { apiRequest } from '../api';
import type { DeviceRuntimeConfigDto, EmployeeAttendanceDto, PagedResult, RawPunchDto } from '../types';

export function AttendanceTab({ onToast }: { onToast: (msg: string, isErr?: boolean) => void }) {
  const [subTab, setSubTab] = useState<'devices' | 'raw' | 'employees'>('devices');
  const [devices, setDevices] = useState<DeviceRuntimeConfigDto[]>([]);
  const [rawPage, setRawPage] = useState<PagedResult<RawPunchDto> | null>(null);
  const [empPage, setEmpPage] = useState<PagedResult<EmployeeAttendanceDto> | null>(null);

  const [page, setPage] = useState(1);
  const [searchEmp, setSearchEmp] = useState('');
  const [enrollFilter, setEnrollFilter] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [reconciling, setReconciling] = useState(false);

  const [showAddDevice, setShowAddDevice] = useState(false);
  const [editingDeviceId, setEditingDeviceId] = useState<number | null>(null);
  const [editDev, setEditDev] = useState({
    deviceName: '',
    deviceIp: '',
    devicePort: '4370',
    deviceSerial: '',
    deviceMachineNumber: '',
    status: true
  });
  const [newDev, setNewDev] = useState({
    deviceName: '',
    deviceIp: '',
    devicePort: '4370',
    deviceSerial: '',
    deviceMachineNumber: '',
    deviceProductCode: '',
    status: true
  });

  async function loadDevices() {
    try {
      setDevices(await apiRequest<DeviceRuntimeConfigDto[]>('/api/devices'));
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Failed to load devices', true);
    }
  }

  async function loadRaw(targetPage = page) {
    try {
      const qs = new URLSearchParams({ page: String(targetPage), pageSize: '25' });
      if (fromDate) qs.set('fromDate', fromDate);
      if (toDate) qs.set('toDate', toDate);
      if (enrollFilter.trim()) qs.set('enrollmentNumber', enrollFilter.trim());
      setRawPage(await apiRequest<PagedResult<RawPunchDto>>(`/api/attendance/raw?${qs}`));
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Failed to load raw punches', true);
    }
  }

  async function loadEmployees(targetPage = page) {
    try {
      const qs = new URLSearchParams({ page: String(targetPage), pageSize: '25' });
      if (fromDate) qs.set('fromDate', fromDate);
      if (toDate) qs.set('toDate', toDate);
      if (searchEmp.trim()) qs.set('search', searchEmp.trim());
      setEmpPage(await apiRequest<PagedResult<EmployeeAttendanceDto>>(`/api/attendance/employees?${qs}`));
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Failed to load employee attendance', true);
    }
  }

  useEffect(() => {
    setPage(1);
    if (subTab === 'devices') void loadDevices();
    else if (subTab === 'raw') void loadRaw(1);
    else void loadEmployees(1);
  }, [subTab]);

  async function handleReconcile() {
    setReconciling(true);
    try {
      const res = await apiRequest<{ message: string }>('/api/attendance/reconcile', {
        method: 'POST',
        body: JSON.stringify({
          fromDate: fromDate || null,
          toDate: toDate || null,
          includeStudents: false,
          forceReprocess: false
        })
      });
      onToast(res.message);
      if (subTab === 'employees') void loadEmployees(1);
      if (subTab === 'raw') void loadRaw(1);
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Reconciliation failed', true);
    } finally {
      setReconciling(false);
    }
  }

  async function handleCreateDevice() {
    try {
      await apiRequest('/api/devices', { method: 'POST', body: JSON.stringify(newDev) });
      onToast(`Saved device ${newDev.deviceName}`);
      setShowAddDevice(false);
      setNewDev({ deviceName: '', deviceIp: '', devicePort: '4370', deviceSerial: '', deviceMachineNumber: '', deviceProductCode: '', status: true });
      void loadDevices();
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Save device failed', true);
    }
  }

  function startEditDevice(d: DeviceRuntimeConfigDto) {
    setEditingDeviceId(d.deviceId);
    setEditDev({
      deviceName: d.deviceName,
      deviceIp: d.deviceIp,
      devicePort: d.devicePort,
      deviceSerial: '',
      deviceMachineNumber: d.deviceMachineNumber ?? '',
      status: d.status
    });
  }

  async function saveEditDevice(deviceId: number) {
    try {
      await apiRequest(`/api/devices/${deviceId}`, { method: 'PUT', body: JSON.stringify(editDev) });
      onToast(`Updated device #${deviceId} (${editDev.deviceName})`);
      setEditingDeviceId(null);
      void loadDevices();
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Update device failed', true);
    }
  }

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex gap-2">
          {(['devices', 'raw', 'employees'] as const).map((t) => (
            <button
              key={t}
              onClick={() => setSubTab(t)}
              className={`rounded-xl px-3.5 py-2 text-xs font-semibold cursor-pointer ${
                subTab === t ? 'bg-sky-600 text-white shadow-xs' : 'bg-white border border-slate-200 text-slate-600 hover:bg-slate-100'
              }`}
            >
              {t === 'devices' ? 'ZKTeco Devices' : t === 'raw' ? 'Raw Punches (15.7M+)' : 'Employee Attendance'}
            </button>
          ))}
        </div>

        <button
          id="btn-reconcile"
          onClick={() => void handleReconcile()}
          disabled={reconciling}
          className="inline-flex items-center gap-1.5 rounded-xl bg-emerald-50 border border-emerald-200 px-3.5 py-2 text-xs font-semibold text-emerald-700 hover:bg-emerald-100 cursor-pointer"
        >
          <Play className="h-3.5 w-3.5" />
          {reconciling ? 'Reconciling Shifts...' : 'Run Shift Reconciliation'}
        </button>
      </div>

      {subTab === 'devices' && (
        <div className="rounded-2xl border border-slate-200 bg-white shadow-xs overflow-hidden">
          <div className="border-b border-slate-200 px-5 py-3.5 flex items-center justify-between">
            <div className="flex items-center gap-2">
              <Cpu className="h-4 w-4 text-sky-600" />
              <h3 className="text-sm font-semibold text-slate-900">Configured ZKTeco Biometric Terminals</h3>
            </div>
            <button
              onClick={() => setShowAddDevice((v) => !v)}
              className="inline-flex items-center gap-1 rounded-lg bg-sky-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-sky-700 cursor-pointer"
            >
              <Plus className="h-3.5 w-3.5" />
              Add Device
            </button>
          </div>

          {showAddDevice && (
            <div className="border-b border-slate-200 bg-slate-50 p-4 grid grid-cols-1 sm:grid-cols-3 gap-3">
              <input placeholder="Device Name" value={newDev.deviceName} onChange={(e) => setNewDev({ ...newDev, deviceName: e.target.value })} className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900" />
              <input placeholder="IP Address" value={newDev.deviceIp} onChange={(e) => setNewDev({ ...newDev, deviceIp: e.target.value })} className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900" />
              <input placeholder="Port (4370)" value={newDev.devicePort} onChange={(e) => setNewDev({ ...newDev, devicePort: e.target.value })} className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900" />
              <input placeholder="Serial Number" value={newDev.deviceSerial} onChange={(e) => setNewDev({ ...newDev, deviceSerial: e.target.value })} className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900" />
              <input placeholder="Machine Number" value={newDev.deviceMachineNumber} onChange={(e) => setNewDev({ ...newDev, deviceMachineNumber: e.target.value })} className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900" />
              <button onClick={() => void handleCreateDevice()} className="rounded-lg bg-emerald-600 px-3 py-2 text-xs font-semibold text-white hover:bg-emerald-700 cursor-pointer">
                Save Device
              </button>
            </div>
          )}

          <div className="overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-slate-100 text-[11px] uppercase text-slate-600">
                <tr>
                  <th className="px-4 py-3">ID</th>
                  <th className="px-4 py-3">Name</th>
                  <th className="px-4 py-3">Endpoint</th>
                  <th className="px-4 py-3">Machine #</th>
                  <th className="px-4 py-3">Window</th>
                  <th className="px-4 py-3">Auto-Clear</th>
                  <th className="px-4 py-3">Status</th>
                  <th className="px-4 py-3 text-right">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-200">
                {devices.map((d) => {
                  const isEditing = editingDeviceId === d.deviceId;
                  return (
                    <tr key={d.deviceId} className="hover:bg-slate-50">
                      <td className="px-4 py-3 text-slate-500">{d.deviceId}</td>
                      <td className="px-4 py-3 font-medium text-slate-900">
                        {isEditing ? (
                          <input value={editDev.deviceName} onChange={(e) => setEditDev({ ...editDev, deviceName: e.target.value })} className="w-full rounded border border-slate-300 bg-white px-2 py-1 text-xs text-slate-900" />
                        ) : (
                          d.deviceName
                        )}
                      </td>
                      <td className="px-4 py-3 font-mono text-sky-700">
                        {isEditing ? (
                          <div className="flex gap-1">
                            <input value={editDev.deviceIp} onChange={(e) => setEditDev({ ...editDev, deviceIp: e.target.value })} className="w-28 rounded border border-slate-300 bg-white px-2 py-1 text-xs text-slate-900" />
                            <input value={editDev.devicePort} onChange={(e) => setEditDev({ ...editDev, devicePort: e.target.value })} className="w-14 rounded border border-slate-300 bg-white px-2 py-1 text-xs text-slate-900" />
                          </div>
                        ) : (
                          `${d.deviceIp}:${d.devicePort}`
                        )}
                      </td>
                      <td className="px-4 py-3 text-slate-600">
                        {isEditing ? (
                          <input value={editDev.deviceMachineNumber} onChange={(e) => setEditDev({ ...editDev, deviceMachineNumber: e.target.value })} className="w-16 rounded border border-slate-300 bg-white px-2 py-1 text-xs text-slate-900" />
                        ) : (
                          d.deviceMachineNumber ?? '-'
                        )}
                      </td>
                      <td className="px-4 py-3 text-slate-600">{d.dailyWindowStart} – {d.dailyWindowEnd}</td>
                      <td className="px-4 py-3 text-slate-600">{d.autoClearDeviceLogsAfterVerifiedSync ? 'Yes' : 'Safe (Off)'}</td>
                      <td className="px-4 py-3">
                        {isEditing ? (
                          <label className="inline-flex items-center gap-1.5 text-xs text-slate-700">
                            <input type="checkbox" checked={editDev.status} onChange={(e) => setEditDev({ ...editDev, status: e.target.checked })} />
                            {editDev.status ? 'Active' : 'Inactive'}
                          </label>
                        ) : (
                          <span className={`rounded-full border px-2 py-0.5 text-[11px] font-semibold ${d.status ? 'border-emerald-200 bg-emerald-50 text-emerald-700' : 'border-slate-200 bg-slate-100 text-slate-600'}`}>
                            {d.status ? 'Active' : 'Inactive'}
                          </span>
                        )}
                      </td>
                      <td className="px-4 py-3 text-right whitespace-nowrap">
                        {isEditing ? (
                          <div className="inline-flex gap-1.5">
                            <button onClick={() => void saveEditDevice(d.deviceId)} className="inline-flex items-center gap-1 rounded bg-emerald-600 px-2 py-1 text-xs font-semibold text-white hover:bg-emerald-700 cursor-pointer">
                              <Save className="h-3 w-3" />
                              Save
                            </button>
                            <button onClick={() => setEditingDeviceId(null)} className="inline-flex items-center gap-1 rounded border border-slate-300 bg-white px-2 py-1 text-xs text-slate-700 hover:bg-slate-100 cursor-pointer">
                              <X className="h-3 w-3" />
                              Cancel
                            </button>
                          </div>
                        ) : (
                          <button onClick={() => startEditDevice(d)} className="inline-flex items-center gap-1 rounded border border-slate-300 bg-white px-2 py-1 text-xs text-sky-700 hover:bg-slate-100 cursor-pointer">
                            <Pencil className="h-3 w-3" />
                            Edit
                          </button>
                        )}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {subTab !== 'devices' && (
        <div className="rounded-2xl border border-slate-200 bg-white p-4 shadow-xs space-y-4">
          <div className="flex flex-wrap items-center gap-2">
            <input type="date" value={fromDate} onChange={(e) => setFromDate(e.target.value)} className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-900" />
            <input type="date" value={toDate} onChange={(e) => setToDate(e.target.value)} className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-900" />
            {subTab === 'raw' ? (
              <input placeholder="Enrollment #" value={enrollFilter} onChange={(e) => setEnrollFilter(e.target.value)} className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-900" />
            ) : (
              <input placeholder="Search Emp ID / Name" value={searchEmp} onChange={(e) => setSearchEmp(e.target.value)} className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-900" />
            )}
            <button
              onClick={() => {
                setPage(1);
                if (subTab === 'raw') void loadRaw(1);
                else void loadEmployees(1);
              }}
              className="inline-flex items-center gap-1 rounded-lg bg-sky-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-sky-700 cursor-pointer"
            >
              <RefreshCw className="h-3.5 w-3.5" />
              Search
            </button>
          </div>

          {subTab === 'raw' && rawPage && (
            <>
              <div className="text-xs text-slate-500">
                Showing page {rawPage.page} of {rawPage.totalPages.toLocaleString()} ({rawPage.totalCount.toLocaleString()} total punches)
              </div>
              <div className="overflow-x-auto">
                <table className="w-full text-left text-xs">
                  <thead className="bg-slate-100 text-[11px] uppercase text-slate-600">
                    <tr>
                      <th className="px-3 py-2.5">ID</th>
                      <th className="px-3 py-2.5">Enrollment #</th>
                      <th className="px-3 py-2.5">Machine #</th>
                      <th className="px-3 py-2.5">Date</th>
                      <th className="px-3 py-2.5">Time</th>
                      <th className="px-3 py-2.5">Synced</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-200">
                    {rawPage.items.map((r) => (
                      <tr key={r.attendaceId} className="hover:bg-slate-50">
                        <td className="px-3 py-2 text-slate-500">{r.attendaceId}</td>
                        <td className="px-3 py-2 font-mono text-slate-900">{r.enrollmentNumber}</td>
                        <td className="px-3 py-2 text-slate-600">{r.machineNumber}</td>
                        <td className="px-3 py-2 text-slate-600">{r.punchDate.slice(0, 10)}</td>
                        <td className="px-3 py-2 font-mono text-sky-700">{r.punchTime}</td>
                        <td className="px-3 py-2">
                          <span className={`rounded border px-2 py-0.5 text-[11px] ${r.syncStatus ? 'border-emerald-200 bg-emerald-50 text-emerald-700' : 'border-amber-200 bg-amber-50 text-amber-700'}`}>
                            {r.syncStatus ? 'Synced' : 'Pending'}
                          </span>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="flex items-center justify-between pt-2">
                <button disabled={page <= 1} onClick={() => { const p = page - 1; setPage(p); void loadRaw(p); }} className="rounded-lg border border-slate-300 bg-white px-3 py-1 text-xs text-slate-700 hover:bg-slate-100 disabled:opacity-40 cursor-pointer">Prev</button>
                <button disabled={page >= rawPage.totalPages} onClick={() => { const p = page + 1; setPage(p); void loadRaw(p); }} className="rounded-lg border border-slate-300 bg-white px-3 py-1 text-xs text-slate-700 hover:bg-slate-100 disabled:opacity-40 cursor-pointer">Next</button>
              </div>
            </>
          )}

          {subTab === 'employees' && empPage && (
            <>
              <div className="text-xs text-slate-500">
                Showing page {empPage.page} of {empPage.totalPages.toLocaleString()} ({empPage.totalCount.toLocaleString()} rows)
              </div>
              <div className="overflow-x-auto">
                <table className="w-full text-left text-xs">
                  <thead className="bg-slate-100 text-[11px] uppercase text-slate-600">
                    <tr>
                      <th className="px-3 py-2.5">Emp ID</th>
                      <th className="px-3 py-2.5">Name</th>
                      <th className="px-3 py-2.5">Date</th>
                      <th className="px-3 py-2.5">Shift</th>
                      <th className="px-3 py-2.5">In / Out</th>
                      <th className="px-3 py-2.5 text-right">Late (min)</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-200">
                    {empPage.items.map((r) => (
                      <tr key={`${r.empHeaderId}-${r.punchDate}`} className="hover:bg-slate-50">
                        <td className="px-3 py-2 font-mono text-sky-700">{r.empId}</td>
                        <td className="px-3 py-2 text-slate-900">{r.employeeName ?? '-'}</td>
                        <td className="px-3 py-2 text-slate-600">{r.punchDate.slice(0, 10)}</td>
                        <td className="px-3 py-2 text-slate-500">{r.startTime} – {r.endTime}</td>
                        <td className="px-3 py-2 font-mono text-emerald-700">{r.inTime ?? '-'} / {r.outTime ?? '-'}</td>
                        <td className={`px-3 py-2 text-right font-semibold ${(r.timeLate ?? 0) > 0 ? 'text-rose-600' : 'text-emerald-700'}`}>
                          {r.timeLate ?? 0}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="flex items-center justify-between pt-2">
                <button disabled={page <= 1} onClick={() => { const p = page - 1; setPage(p); void loadEmployees(p); }} className="rounded-lg border border-slate-300 bg-white px-3 py-1 text-xs text-slate-700 hover:bg-slate-100 disabled:opacity-40 cursor-pointer">Prev</button>
                <button disabled={page >= empPage.totalPages} onClick={() => { const p = page + 1; setPage(p); void loadEmployees(p); }} className="rounded-lg border border-slate-300 bg-white px-3 py-1 text-xs text-slate-700 hover:bg-slate-100 disabled:opacity-40 cursor-pointer">Next</button>
              </div>
            </>
          )}
        </div>
      )}
    </div>
  );
}
