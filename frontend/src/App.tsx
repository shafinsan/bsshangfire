import { useState } from 'react';
import { Activity, Bell, Cpu, DollarSign, LayoutDashboard, Settings } from 'lucide-react';
import { OverviewTab } from './components/OverviewTab';
import { AttendanceTab } from './components/AttendanceTab';
import { CollectionTab } from './components/CollectionTab';
import { DueTab } from './components/DueTab';
import { JobsOutboxTab } from './components/JobsOutboxTab';
import { SettingsTab } from './components/SettingsTab';

type TabKey = 'overview' | 'attendance' | 'collections' | 'due' | 'jobs' | 'settings';

export default function App() {
  const [activeTab, setActiveTab] = useState<TabKey>('overview');
  const [toast, setToast] = useState<{ msg: string; isErr: boolean } | null>(null);

  function showToast(msg: string, isErr = false) {
    setToast({ msg, isErr });
    setTimeout(() => setToast(null), 5000);
  }

  const navItems: { key: TabKey; label: string; icon: typeof LayoutDashboard }[] = [
    { key: 'overview', label: 'Overview', icon: LayoutDashboard },
    { key: 'attendance', label: 'Attendance & Devices', icon: Cpu },
    { key: 'collections', label: 'Collections', icon: DollarSign },
    { key: 'due', label: 'Due Alerts & CSV', icon: Bell },
    { key: 'jobs', label: 'Jobs & Outbox', icon: Activity },
    { key: 'settings', label: 'Settings', icon: Settings }
  ];

  return (
    <div className="min-h-screen flex flex-col bg-slate-50 text-slate-900">
      <header className="sticky top-0 z-40 border-b border-slate-200 bg-white/95 backdrop-blur-md shadow-xs">
        <div className="mx-auto max-w-7xl px-4 py-3 flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-3">
            <div className="h-9 w-9 rounded-xl bg-gradient-to-br from-sky-600 to-indigo-600 flex items-center justify-center font-bold text-white text-sm shadow-xs">
              BSS
            </div>
            <div>
              <h1 className="text-sm font-bold text-slate-900">BSS Automation Suite</h1>
            </div>
          </div>
        </div>

        <nav className="mx-auto max-w-7xl px-4 pb-2.5 flex flex-wrap gap-1.5">
          {navItems.map((item) => {
            const Icon = item.icon;
            const active = activeTab === item.key;
            return (
              <button
                key={item.key}
                id={`nav-${item.key}`}
                onClick={() => setActiveTab(item.key)}
                className={`inline-flex items-center gap-1.5 rounded-xl px-3 py-1.5 text-xs font-semibold transition cursor-pointer ${
                  active ? 'bg-sky-600 text-white shadow-xs' : 'text-slate-600 hover:bg-slate-100 hover:text-slate-900'
                }`}
              >
                <Icon className="h-3.5 w-3.5" />
                {item.label}
              </button>
            );
          })}
        </nav>
      </header>

      {toast && (
        <div
          role="status"
          className={`fixed bottom-5 right-5 z-50 max-w-md rounded-xl border px-4 py-3 text-xs font-medium shadow-lg ${
            toast.isErr
              ? 'border-rose-300 bg-rose-50 text-rose-800'
              : 'border-emerald-300 bg-emerald-50 text-emerald-800'
          }`}
        >
          {toast.msg}
        </div>
      )}

      <main className="mx-auto w-full max-w-7xl flex-1 px-4 py-6">
        {activeTab === 'overview' && <OverviewTab onToast={showToast} />}
        {activeTab === 'attendance' && <AttendanceTab onToast={showToast} />}
        {activeTab === 'collections' && <CollectionTab onToast={showToast} />}
        {activeTab === 'due' && <DueTab onToast={showToast} />}
        {activeTab === 'jobs' && <JobsOutboxTab onToast={showToast} />}
        {activeTab === 'settings' && <SettingsTab onToast={showToast} />}
      </main>
    </div>
  );
}
