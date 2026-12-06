import { useEffect, useState } from 'react';
import { Activity, Cpu, Database, MessageSquare, Play, RefreshCw, ShieldAlert } from 'lucide-react';
import { apiRequest } from '../api';
import type { DashboardSummaryDto } from '../types';

export function OverviewTab({ onToast }: { onToast: (msg: string, isErr?: boolean) => void }) {
  const [data, setData] = useState<DashboardSummaryDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [triggering, setTriggering] = useState<string | null>(null);

  async function load() {
    setLoading(true);
    try {
      const res = await apiRequest<DashboardSummaryDto>('/api/dashboard/summary');
      setData(res);
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Failed to load dashboard', true);
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void load();
  }, []);

  async function triggerJob(jobKey: string) {
    setTriggering(jobKey);
    try {
      const res = await apiRequest<{ hangfireJobId: string }>(`/api/jobs/${jobKey}/trigger`, { method: 'POST' });
      onToast(`Triggered '${jobKey}' (Hangfire ID: ${res.hangfireJobId})`);
      setTimeout(() => void load(), 1200);
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Trigger failed', true);
    } finally {
      setTriggering(null);
    }
  }

  if (loading && !data) {
    return <div className="p-8 text-center text-slate-500">Loading telemetry from mvc-test...</div>;
  }
  if (!data) return null;

  const cards = [
    {
      label: 'Raw Biometric Punches',
      value: data.totalRawPunches.toLocaleString(),
      sub: `Unsynced: ${data.unsyncedPunchesCount.toLocaleString()} | Today: ${data.todayRawPunches.toLocaleString()}`,
      icon: Database,
      accent: 'text-sky-600'
    },
    {
      label: 'Today Employee Attendance',
      value: data.todayEmployeeAttendanceCount.toLocaleString(),
      sub: `Active Period: ${data.activePeriodName ?? 'N/A'} | Session: ${data.activeSessionName ?? 'N/A'}`,
      icon: Activity,
      accent: 'text-emerald-600'
    },
    {
      label: 'ZKTeco Devices',
      value: `${data.activeDevicesCount} / ${data.totalDevicesCount}`,
      sub: 'Configured in BSS_ATTENDANCE_DEVICES',
      icon: Cpu,
      accent: 'text-violet-600'
    },
    {
      label: 'SMS & Outbox Queue',
      value: data.todaySmsSentCount.toLocaleString(),
      sub: `Pending: ${data.pendingOutboxCount} | Failed: ${data.failedOutboxCount}`,
      icon: MessageSquare,
      accent: 'text-amber-600'
    }
  ];

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 className="text-xl font-bold text-slate-900">System Telemetry & Scheduler Overview</h2>
          <p className="text-xs text-slate-500">Real-time operational snapshot connected to local mvc-test SQL Server</p>
        </div>
        <div className="flex items-center gap-2">
          <span
            className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1 text-xs font-semibold border ${
              data.isDryRunMode
                ? 'border-emerald-200 bg-emerald-50 text-emerald-700'
                : 'border-rose-200 bg-rose-50 text-rose-700'
            }`}
          >
            <ShieldAlert className="h-3.5 w-3.5" />
            {data.isDryRunMode ? 'Dry-Run Mode Active (Safe)' : 'Live SMS/Email Active'}
          </span>
          <button
            onClick={() => void load()}
            className="inline-flex items-center gap-1.5 rounded-xl border border-slate-300 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-100 cursor-pointer"
          >
            <RefreshCw className="h-3.5 w-3.5" />
            Refresh
          </button>
        </div>
      </div>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
        {cards.map((c) => {
          const Icon = c.icon;
          return (
            <div key={c.label} className="rounded-2xl border border-slate-200 bg-white p-5 shadow-xs">
              <div className="flex items-center justify-between">
                <span className="text-xs font-medium text-slate-500">{c.label}</span>
                <Icon className={`h-4 w-4 ${c.accent}`} />
              </div>
              <div className="mt-2 text-2xl font-bold text-slate-900">{c.value}</div>
              <div className="mt-1 text-[11px] text-slate-500">{c.sub}</div>
            </div>
          );
        })}
      </div>

      <div className="grid grid-cols-1 gap-6 lg:grid-cols-2">
        <div className="rounded-2xl border border-slate-200 bg-white shadow-xs overflow-hidden">
          <div className="border-b border-slate-200 px-5 py-3.5 flex items-center justify-between">
            <h3 className="text-sm font-semibold text-slate-900">Hangfire Recurring Schedules</h3>
            <a href="/hangfire" target="_blank" rel="noreferrer" className="text-xs font-medium text-sky-600 hover:underline">
              Open Hangfire UI →
            </a>
          </div>
          <div className="divide-y divide-slate-200">
            {data.schedules.map((s) => (
              <div key={s.jobKey} className="px-5 py-3.5 flex items-center justify-between gap-3">
                <div>
                  <div className="flex items-center gap-2">
                    <span className="text-sm font-medium text-slate-900">{s.displayName}</span>
                    <span
                      className={`rounded-full border px-2 py-0.5 text-[10px] font-semibold ${
                        s.isEnabled ? 'border-emerald-200 bg-emerald-50 text-emerald-700' : 'border-slate-200 bg-slate-100 text-slate-600'
                      }`}
                    >
                      {s.isEnabled ? 'Enabled' : 'Paused'}
                    </span>
                  </div>
                  <div className="text-xs text-slate-500 mt-0.5">
                    Cron: <code className="text-sky-700 font-medium">{s.cronExpression}</code> • Service: <code className="text-slate-700">{s.serviceShortName}</code>
                    {s.lastStatus ? ` • Last: ${s.lastStatus}` : ''}
                  </div>
                </div>
                <button
                  onClick={() => void triggerJob(s.jobKey)}
                  disabled={triggering === s.jobKey}
                  className="inline-flex items-center gap-1 rounded-lg bg-sky-50 border border-sky-200 px-2.5 py-1.5 text-xs font-semibold text-sky-700 hover:bg-sky-100 cursor-pointer"
                >
                  <Play className="h-3 w-3" />
                  {triggering === s.jobKey ? 'Running...' : 'Run'}
                </button>
              </div>
            ))}
          </div>
        </div>

        <div className="rounded-2xl border border-slate-200 bg-white shadow-xs overflow-hidden">
          <div className="border-b border-slate-200 px-5 py-3.5">
            <h3 className="text-sm font-semibold text-slate-900">Recent Job Executions</h3>
          </div>
          <div className="overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-slate-100 text-[11px] uppercase text-slate-600">
                <tr>
                  <th className="px-4 py-2.5">Job</th>
                  <th className="px-4 py-2.5">Source</th>
                  <th className="px-4 py-2.5">Status</th>
                  <th className="px-4 py-2.5 text-right">Processed</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-200">
                {data.recentExecutions.length === 0 ? (
                  <tr>
                    <td colSpan={4} className="px-4 py-6 text-center text-slate-500">
                      No executions recorded yet. Trigger a job to test!
                    </td>
                  </tr>
                ) : (
                  data.recentExecutions.map((e) => (
                    <tr key={e.executionId} className="hover:bg-slate-50">
                      <td className="px-4 py-2.5 font-medium text-slate-900">{e.jobKey}</td>
                      <td className="px-4 py-2.5 text-slate-600">{e.triggerSource}</td>
                      <td className="px-4 py-2.5">
                        <span className="rounded bg-sky-50 border border-sky-200 px-2 py-0.5 text-[11px] text-sky-700">{e.status}</span>
                      </td>
                      <td className="px-4 py-2.5 text-right text-slate-700">
                        {e.totalProcessed} ({e.successCount} ok)
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </div>
      </div>
    </div>
  );
}
