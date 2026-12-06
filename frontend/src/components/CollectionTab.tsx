import { useEffect, useState } from 'react';
import { RefreshCw, Send } from 'lucide-react';
import { apiRequest } from '../api';
import type { CollectionSummaryDto } from '../types';

export function CollectionTab({ onToast }: { onToast: (msg: string, isErr?: boolean) => void }) {
  const todayStr = new Date().toISOString().slice(0, 10);
  const [date, setDate] = useState(todayStr);
  const [monthStr, setMonthStr] = useState(todayStr.slice(0, 7));
  const [mode, setMode] = useState<'daily' | 'monthly'>('daily');
  const [force, setForce] = useState(false);
  const [summary, setSummary] = useState<CollectionSummaryDto | null>(null);
  const [loading, setLoading] = useState(false);

  async function loadPreview() {
    setLoading(true);
    try {
      if (mode === 'daily') {
        setSummary(await apiRequest<CollectionSummaryDto>(`/api/collections/preview/daily?date=${date}`));
      } else {
        const [y, m] = monthStr.split('-');
        setSummary(await apiRequest<CollectionSummaryDto>(`/api/collections/preview/monthly?year=${y}&month=${Number(m)}`));
      }
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Preview failed', true);
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void loadPreview();
  }, [mode]);

  async function dispatchAlert() {
    setLoading(true);
    try {
      const path =
        mode === 'daily'
          ? `/api/collections/run/daily?date=${date}&force=${force}`
          : `/api/collections/run/monthly?year=${monthStr.split('-')[0]}&month=${Number(monthStr.split('-')[1])}&force=${force}`;
      const res = await apiRequest<{ message: string; status: string }>(path, { method: 'POST' });
      onToast(`${res.status}: ${res.message}`);
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Dispatch failed', true);
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2">
          <button onClick={() => setMode('daily')} className={`rounded-xl px-3.5 py-2 text-xs font-semibold cursor-pointer ${mode === 'daily' ? 'bg-sky-600 text-white shadow-xs' : 'bg-white border border-slate-200 text-slate-600 hover:bg-slate-100'}`}>Daily Collection</button>
          <button onClick={() => setMode('monthly')} className={`rounded-xl px-3.5 py-2 text-xs font-semibold cursor-pointer ${mode === 'monthly' ? 'bg-sky-600 text-white shadow-xs' : 'bg-white border border-slate-200 text-slate-600 hover:bg-slate-100'}`}>Monthly Collection</button>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          {mode === 'daily' ? (
            <input type="date" value={date} onChange={(e) => setDate(e.target.value)} className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-900" />
          ) : (
            <input type="month" value={monthStr} onChange={(e) => setMonthStr(e.target.value)} className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-900" />
          )}
          <label className="inline-flex items-center gap-1.5 text-xs text-slate-700">
            <input type="checkbox" checked={force} onChange={(e) => setForce(e.target.checked)} />
            Force Re-run
          </label>
          <button onClick={() => void loadPreview()} disabled={loading} className="inline-flex items-center gap-1 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-700 hover:bg-slate-100 cursor-pointer">
            <RefreshCw className="h-3.5 w-3.5" />
            Preview
          </button>
          <button onClick={() => void dispatchAlert()} disabled={loading} className="inline-flex items-center gap-1 rounded-lg bg-emerald-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-emerald-700 cursor-pointer">
            <Send className="h-3.5 w-3.5" />
            Dispatch Alert
          </button>
        </div>
      </div>

      {summary && (
        <div className="space-y-4">
          <div className="grid grid-cols-2 sm:grid-cols-5 gap-3">
            <div className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs">
              <div className="text-[11px] text-slate-500">Period</div>
              <div className="mt-1 text-lg font-bold text-slate-900">{summary.periodLabel}</div>
            </div>
            <div className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs">
              <div className="text-[11px] text-slate-500">Gross Bill</div>
              <div className="mt-1 text-lg font-bold text-slate-900">{summary.totalBillAmount.toLocaleString()}</div>
            </div>
            <div className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs">
              <div className="text-[11px] text-slate-500">Discount</div>
              <div className="mt-1 text-lg font-bold text-amber-600">{summary.totalDiscountAmount.toLocaleString()}</div>
            </div>
            <div className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs">
              <div className="text-[11px] text-slate-500">Net Received</div>
              <div className="mt-1 text-lg font-bold text-emerald-700">{summary.totalNetReceived.toLocaleString()}</div>
            </div>
            <div className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs">
              <div className="text-[11px] text-slate-500">Bills / Students</div>
              <div className="mt-1 text-lg font-bold text-sky-700">{summary.totalBillCount} / {summary.uniqueStudentCount}</div>
            </div>
          </div>

          <div className="rounded-2xl border border-slate-200 bg-white shadow-xs overflow-hidden">
            <table className="w-full text-left text-xs">
              <thead className="bg-slate-100 text-[11px] uppercase text-slate-600">
                <tr>
                  <th className="px-4 py-3">Receive Type</th>
                  <th className="px-4 py-3 text-right">Transactions</th>
                  <th className="px-4 py-3 text-right">Bill Amount</th>
                  <th className="px-4 py-3 text-right">Discount</th>
                  <th className="px-4 py-3 text-right">Net Received</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-200">
                {summary.breakdown.length === 0 ? (
                  <tr>
                    <td colSpan={5} className="px-4 py-6 text-center text-slate-500">No collections found for {summary.periodLabel}.</td>
                  </tr>
                ) : (
                  summary.breakdown.map((b) => (
                    <tr key={b.receiveTypeId} className="hover:bg-slate-50">
                      <td className="px-4 py-2.5 text-slate-900 font-medium">{b.receiveTypeName}</td>
                      <td className="px-4 py-2.5 text-right text-slate-600">{b.transactionCount}</td>
                      <td className="px-4 py-2.5 text-right text-slate-600">{b.billAmount.toLocaleString()}</td>
                      <td className="px-4 py-2.5 text-right text-amber-600">{b.discountAmount.toLocaleString()}</td>
                      <td className="px-4 py-2.5 text-right font-semibold text-emerald-700">{b.netReceived.toLocaleString()}</td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </div>
  );
}
