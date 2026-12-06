import { useEffect, useState } from 'react';
import { Play, RefreshCw, RotateCcw } from 'lucide-react';
import { apiRequest } from '../api';
import type { JobExecutionDto, OutboxItemDto, PagedResult } from '../types';

export function JobsOutboxTab({ onToast }: { onToast: (msg: string, isErr?: boolean) => void }) {
  const [execs, setExecs] = useState<PagedResult<JobExecutionDto> | null>(null);
  const [outbox, setOutbox] = useState<PagedResult<OutboxItemDto> | null>(null);
  const [subTab, setSubTab] = useState<'executions' | 'outbox'>('executions');
  const [processing, setProcessing] = useState(false);

  async function loadAll() {
    try {
      const [ex, ob] = await Promise.all([
        apiRequest<PagedResult<JobExecutionDto>>('/api/jobs/executions?page=1&pageSize=30'),
        apiRequest<PagedResult<OutboxItemDto>>('/api/jobs/outbox?page=1&pageSize=30')
      ]);
      setExecs(ex);
      setOutbox(ob);
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Failed to load jobs/outbox', true);
    }
  }

  useEffect(() => {
    void loadAll();
  }, []);

  async function processOutbox() {
    setProcessing(true);
    try {
      const res = await apiRequest<{ processed: number }>('/api/jobs/outbox/process', { method: 'POST' });
      onToast(`Processed ${res.processed} queued outbox item(s)`);
      void loadAll();
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Outbox processing failed', true);
    } finally {
      setProcessing(false);
    }
  }

  async function retryItem(id: number) {
    try {
      await apiRequest(`/api/jobs/outbox/${id}/retry`, { method: 'POST' });
      onToast(`Queued outbox item #${id} for immediate retry`);
      void loadAll();
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Retry failed', true);
    }
  }

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex gap-2">
          <button onClick={() => setSubTab('executions')} className={`rounded-xl px-3.5 py-2 text-xs font-semibold cursor-pointer ${subTab === 'executions' ? 'bg-sky-600 text-white shadow-xs' : 'bg-white border border-slate-200 text-slate-600 hover:bg-slate-100'}`}>
            Job Execution History
          </button>
          <button onClick={() => setSubTab('outbox')} className={`rounded-xl px-3.5 py-2 text-xs font-semibold cursor-pointer ${subTab === 'outbox' ? 'bg-sky-600 text-white shadow-xs' : 'bg-white border border-slate-200 text-slate-600 hover:bg-slate-100'}`}>
            Notification Outbox ({outbox?.totalCount ?? 0})
          </button>
        </div>

        <div className="flex gap-2">
          <button onClick={() => void loadAll()} className="inline-flex items-center gap-1 rounded-xl border border-slate-300 bg-white px-3 py-2 text-xs text-slate-700 hover:bg-slate-100 cursor-pointer">
            <RefreshCw className="h-3.5 w-3.5" />
            Refresh
          </button>
          <button onClick={() => void processOutbox()} disabled={processing} className="inline-flex items-center gap-1 rounded-xl bg-emerald-600 px-3 py-2 text-xs font-semibold text-white hover:bg-emerald-700 cursor-pointer">
            <Play className="h-3.5 w-3.5" />
            {processing ? 'Processing...' : 'Flush Outbox Now'}
          </button>
        </div>
      </div>

      {subTab === 'executions' && execs && (
        <div className="rounded-2xl border border-slate-200 bg-white shadow-xs overflow-hidden">
          <table className="w-full text-left text-xs">
            <thead className="bg-slate-100 text-[11px] uppercase text-slate-600">
              <tr>
                <th className="px-4 py-3">ID</th>
                <th className="px-4 py-3">Job Key</th>
                <th className="px-4 py-3">Trigger</th>
                <th className="px-4 py-3">Status</th>
                <th className="px-4 py-3">Counts (Total / OK / Fail / Skip)</th>
                <th className="px-4 py-3">Started</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-200">
              {execs.items.map((e) => (
                <tr key={e.executionId} className="hover:bg-slate-50">
                  <td className="px-4 py-2.5 text-slate-500">{e.executionId}</td>
                  <td className="px-4 py-2.5 font-medium text-slate-900">{e.jobKey}</td>
                  <td className="px-4 py-2.5 text-slate-600">{e.triggerSource}</td>
                  <td className="px-4 py-2.5"><span className="rounded bg-sky-50 border border-sky-200 px-2 py-0.5 text-sky-700">{e.status}</span></td>
                  <td className="px-4 py-2.5 text-slate-600">{e.totalProcessed} / {e.successCount} / {e.failedCount} / {e.skippedCount}</td>
                  <td className="px-4 py-2.5 text-slate-500">{e.startedAt.slice(0, 19).replace('T', ' ')}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {subTab === 'outbox' && outbox && (
        <div className="rounded-2xl border border-slate-200 bg-white shadow-xs overflow-hidden">
          <table className="w-full text-left text-xs">
            <thead className="bg-slate-100 text-[11px] uppercase text-slate-600">
              <tr>
                <th className="px-4 py-3">ID</th>
                <th className="px-4 py-3">Channel</th>
                <th className="px-4 py-3">Recipient</th>
                <th className="px-4 py-3">Status</th>
                <th className="px-4 py-3">Retries</th>
                <th className="px-4 py-3">Action</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-200">
              {outbox.items.map((o) => (
                <tr key={o.outboxId} className="hover:bg-slate-50">
                  <td className="px-4 py-2.5 text-slate-500">{o.outboxId}</td>
                  <td className="px-4 py-2.5 text-slate-900">{o.channel}</td>
                  <td className="px-4 py-2.5 font-mono text-sky-700">{o.recipient}</td>
                  <td className="px-4 py-2.5"><span className="rounded bg-emerald-50 border border-emerald-200 px-2 py-0.5 text-emerald-700">{o.status}</span></td>
                  <td className="px-4 py-2.5 text-slate-600">{o.retryCount} / {o.maxRetries}</td>
                  <td className="px-4 py-2.5">
                    {o.status === 'Failed' && (
                      <button onClick={() => void retryItem(o.outboxId)} className="inline-flex items-center gap-1 rounded bg-amber-50 border border-amber-200 px-2 py-1 text-amber-700 hover:bg-amber-100 cursor-pointer">
                        <RotateCcw className="h-3 w-3" />
                        Retry
                      </button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
