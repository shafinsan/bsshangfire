import { useEffect, useState } from 'react';
import { Download, Mail, RefreshCw, RotateCcw, Send } from 'lucide-react';
import { apiRequest, downloadFile } from '../api';
import type { DueListReportDto, DueSmsHistoryDto, PagedResult } from '../types';

export function DueTab({ onToast }: { onToast: (msg: string, isErr?: boolean) => void }) {
  const [subTab, setSubTab] = useState<'report' | 'history'>('report');
  const [report, setReport] = useState<DueListReportDto | null>(null);
  const [history, setHistory] = useState<PagedResult<DueSmsHistoryDto> | null>(null);
  const [loading, setLoading] = useState(false);
  const [onlyErrors, setOnlyErrors] = useState(false);
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);

  async function loadReport() {
    setLoading(true);
    try {
      setReport(await apiRequest<DueListReportDto>('/api/due/report'));
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Failed to load due report', true);
    } finally {
      setLoading(false);
    }
  }

  async function loadHistory(targetPage = page) {
    setLoading(true);
    try {
      const qs = new URLSearchParams({ page: String(targetPage), pageSize: '25' });
      if (onlyErrors) qs.set('onlyErrors', 'true');
      if (search.trim()) qs.set('search', search.trim());
      setHistory(await apiRequest<PagedResult<DueSmsHistoryDto>>(`/api/due/history?${qs}`));
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Failed to load due SMS history', true);
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    if (subTab === 'report') void loadReport();
    else void loadHistory(1);
  }, [subTab]);

  async function runAlerts(retryFailedOnly = false) {
    setLoading(true);
    try {
      const res = await apiRequest<{ message: string; status: string }>('/api/due/alerts/run', {
        method: 'POST',
        body: JSON.stringify({ overrideTier: retryFailedOnly ? null : 4, forceResendToday: false, retryFailedOnly })
      });
      onToast(`${res.status}: ${res.message}`);
      if (subTab === 'history') void loadHistory(1);
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Due SMS dispatch failed', true);
    } finally {
      setLoading(false);
    }
  }

  async function sendDueListEmail() {
    setLoading(true);
    try {
      const res = await apiRequest<{ message: string; status: string }>('/api/due/report/send?force=true', { method: 'POST' });
      onToast(`${res.status}: ${res.message}`);
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Send due list email failed', true);
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex gap-2">
          <button onClick={() => setSubTab('report')} className={`rounded-xl px-3.5 py-2 text-xs font-semibold cursor-pointer ${subTab === 'report' ? 'bg-sky-600 text-white shadow-xs' : 'bg-white border border-slate-200 text-slate-600 hover:bg-slate-100'}`}>
            Class-Wise Due Report
          </button>
          <button onClick={() => setSubTab('history')} className={`rounded-xl px-3.5 py-2 text-xs font-semibold cursor-pointer ${subTab === 'history' ? 'bg-sky-600 text-white shadow-xs' : 'bg-white border border-slate-200 text-slate-600 hover:bg-slate-100'}`}>
            Due SMS History
          </button>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <button onClick={() => void downloadFile('/api/due/report/csv', 'DueList.csv')} className="inline-flex items-center gap-1.5 rounded-xl border border-slate-300 bg-white px-3 py-2 text-xs font-medium text-slate-700 hover:bg-slate-100 cursor-pointer">
            <Download className="h-3.5 w-3.5" />
            Download CSV
          </button>
          <button onClick={() => void sendDueListEmail()} disabled={loading} className="inline-flex items-center gap-1.5 rounded-xl border border-indigo-200 bg-indigo-50 px-3 py-2 text-xs font-semibold text-indigo-700 hover:bg-indigo-100 cursor-pointer">
            <Mail className="h-3.5 w-3.5" />
            Email Due CSV
          </button>
          <button onClick={() => void runAlerts(true)} disabled={loading} className="inline-flex items-center gap-1.5 rounded-xl border border-amber-200 bg-amber-50 px-3 py-2 text-xs font-semibold text-amber-700 hover:bg-amber-100 cursor-pointer">
            <RotateCcw className="h-3.5 w-3.5" />
            Retry Failed SMS
          </button>
          <button onClick={() => void runAlerts(false)} disabled={loading} className="inline-flex items-center gap-1.5 rounded-xl bg-emerald-600 px-3 py-2 text-xs font-semibold text-white hover:bg-emerald-700 cursor-pointer">
            <Send className="h-3.5 w-3.5" />
            Run Due SMS
          </button>
        </div>
      </div>

      {subTab === 'report' && report && (
        <div className="space-y-4">
          <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
            <div className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs">
              <div className="text-xs text-slate-500">Active Session</div>
              <div className="mt-1 text-lg font-bold text-slate-900">{report.sessionName}</div>
            </div>
            <div className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs">
              <div className="text-xs text-slate-500">Total Due Students</div>
              <div className="mt-1 text-lg font-bold text-sky-700">{report.totalStudents.toLocaleString()}</div>
            </div>
            <div className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs">
              <div className="text-xs text-slate-500">Grand Total Due</div>
              <div className="mt-1 text-lg font-bold text-rose-600">{report.grandTotalDue.toLocaleString()}</div>
            </div>
          </div>

          <div className="rounded-2xl border border-slate-200 bg-white shadow-xs overflow-hidden">
            <div className="border-b border-slate-200 px-4 py-3 text-sm font-semibold text-slate-900">Class-Wise Breakdown</div>
            <table className="w-full text-left text-xs">
              <thead className="bg-slate-100 text-[11px] uppercase text-slate-600">
                <tr>
                  <th className="px-4 py-2.5">Class Name</th>
                  <th className="px-4 py-2.5 text-right">Students</th>
                  <th className="px-4 py-2.5 text-right">Due Months</th>
                  <th className="px-4 py-2.5 text-right">Total Due Amount</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-200">
                {report.classSummaries.map((c) => (
                  <tr key={c.className} className="hover:bg-slate-50">
                    <td className="px-4 py-2.5 font-medium text-slate-900">{c.className}</td>
                    <td className="px-4 py-2.5 text-right text-slate-600">{c.studentCount}</td>
                    <td className="px-4 py-2.5 text-right text-slate-600">{c.totalDueMonths}</td>
                    <td className="px-4 py-2.5 text-right font-semibold text-amber-700">{c.totalDueAmount.toLocaleString()}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {subTab === 'history' && (
        <div className="rounded-2xl border border-slate-200 bg-white p-4 shadow-xs space-y-4">
          <div className="flex flex-wrap items-center gap-3">
            <input placeholder="Student ID / Name" value={search} onChange={(e) => setSearch(e.target.value)} className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-900" />
            <label className="inline-flex items-center gap-1.5 text-xs text-slate-700">
              <input type="checkbox" checked={onlyErrors} onChange={(e) => setOnlyErrors(e.target.checked)} />
              Failed Only
            </label>
            <button onClick={() => { setPage(1); void loadHistory(1); }} className="inline-flex items-center gap-1 rounded-lg bg-sky-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-sky-700 cursor-pointer">
              <RefreshCw className="h-3.5 w-3.5" />
              Search
            </button>
          </div>

          {history && (
            <>
              <div className="overflow-x-auto">
                <table className="w-full text-left text-xs">
                  <thead className="bg-slate-100 text-[11px] uppercase text-slate-600">
                    <tr>
                      <th className="px-3 py-2.5">Student ID</th>
                      <th className="px-3 py-2.5">Name</th>
                      <th className="px-3 py-2.5">Mobile</th>
                      <th className="px-3 py-2.5">Tier</th>
                      <th className="px-3 py-2.5">Date</th>
                      <th className="px-3 py-2.5">Status</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-200">
                    {history.items.map((h) => (
                      <tr key={h.dueSmsHistoryId} className="hover:bg-slate-50">
                        <td className="px-3 py-2 font-mono text-sky-700">{h.studentId}</td>
                        <td className="px-3 py-2 text-slate-900">{h.studentName}</td>
                        <td className="px-3 py-2 font-mono text-slate-600">{h.mobileNumber}</td>
                        <td className="px-3 py-2 text-slate-600">{h.dueType}</td>
                        <td className="px-3 py-2 text-slate-500">{h.smsSendingDate.slice(0, 16).replace('T', ' ')}</td>
                        <td className="px-3 py-2">
                          <span className={`rounded border px-2 py-0.5 text-[11px] ${h.isError ? 'border-rose-200 bg-rose-50 text-rose-700' : 'border-emerald-200 bg-emerald-50 text-emerald-700'}`}>
                            {h.responseMessage ?? (h.isError ? 'Error' : 'OK')}
                          </span>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="flex items-center justify-between pt-2">
                <span className="text-xs text-slate-500">Page {history.page} of {history.totalPages} ({history.totalCount.toLocaleString()} records)</span>
                <div className="flex gap-2">
                  <button disabled={page <= 1} onClick={() => { const p = page - 1; setPage(p); void loadHistory(p); }} className="rounded-lg border border-slate-300 bg-white px-3 py-1 text-xs text-slate-700 hover:bg-slate-100 disabled:opacity-40 cursor-pointer">Prev</button>
                  <button disabled={page >= history.totalPages} onClick={() => { const p = page + 1; setPage(p); void loadHistory(p); }} className="rounded-lg border border-slate-300 bg-white px-3 py-1 text-xs text-slate-700 hover:bg-slate-100 disabled:opacity-40 cursor-pointer">Next</button>
                </div>
              </div>
            </>
          )}
        </div>
      )}
    </div>
  );
}
