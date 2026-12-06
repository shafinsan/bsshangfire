import { useEffect, useState } from 'react';
import { Pencil, Save, Send, X } from 'lucide-react';
import { apiRequest } from '../api';
import type {
  AuditTrailDto,
  EmailSettingDto,
  JobScheduleDto,
  PagedResult,
  ServiceSettingDto,
  SingleTestNotificationResult,
  SystemSettingDto,
  TemplateDto
} from '../types';

export function SettingsTab({ onToast }: { onToast: (msg: string, isErr?: boolean) => void }) {
  const [subTab, setSubTab] = useState<'services' | 'schedules' | 'system' | 'emails' | 'templates' | 'audit' | 'liveTest'>('services');
  const [services, setServices] = useState<ServiceSettingDto[]>([]);
  const [schedules, setSchedules] = useState<JobScheduleDto[]>([]);
  const [systemSettings, setSystemSettings] = useState<SystemSettingDto[]>([]);
  const [editedValues, setEditedValues] = useState<Record<string, string>>({});
  const [emails, setEmails] = useState<EmailSettingDto[]>([]);
  const [editingEmailId, setEditingEmailId] = useState<number | null>(null);
  const [editEmailForm, setEditEmailForm] = useState({ emailName: '', emailShortName: '', newSmtpPassword: '', status: true });
  const [templates, setTemplates] = useState<TemplateDto[]>([]);
  const [editedTemplates, setEditedTemplates] = useState<Record<number, string>>({});
  const [audits, setAudits] = useState<PagedResult<AuditTrailDto> | null>(null);
  const [newEmail, setNewEmail] = useState({ emailName: '', emailShortName: '', newSmtpPassword: '', status: true });
  const [testForm, setTestForm] = useState({
    sendSms: true,
    sendEmail: true,
    useActualData: true,
    simulateOnly: false,
    smsRecipient: '',
    smsMessage: '',
    emailRecipient: '',
    emailSubject: '',
    emailSettingId: ''
  });
  const [testRunning, setTestRunning] = useState(false);
  const [testResult, setTestResult] = useState<SingleTestNotificationResult | null>(null);

  async function loadTabData() {
    try {
      if (subTab === 'services') {
        setServices(await apiRequest<ServiceSettingDto[]>('/api/settings/services'));
      } else if (subTab === 'schedules') {
        setSchedules(await apiRequest<JobScheduleDto[]>('/api/settings/schedules'));
      } else if (subTab === 'system') {
        const list = await apiRequest<SystemSettingDto[]>('/api/settings/system');
        setSystemSettings(list);
        const map: Record<string, string> = {};
        list.forEach((item) => { map[item.key] = item.value; });
        setEditedValues(map);
      } else if (subTab === 'emails') {
        setEmails(await apiRequest<EmailSettingDto[]>('/api/settings/emails'));
      } else if (subTab === 'templates') {
        const list = await apiRequest<TemplateDto[]>('/api/settings/templates');
        setTemplates(list);
        const tmap: Record<number, string> = {};
        list.forEach((t) => { tmap[t.flexValueId] = t.templateText ?? ''; });
        setEditedTemplates(tmap);
      } else if (subTab === 'audit') {
        setAudits(await apiRequest<PagedResult<AuditTrailDto>>('/api/settings/audit?page=1&pageSize=30'));
      } else {
        const [sysList, emailList] = await Promise.all([
          apiRequest<SystemSettingDto[]>('/api/settings/system'),
          apiRequest<EmailSettingDto[]>('/api/settings/emails')
        ]);
        setSystemSettings(sysList);
        setEmails(emailList);
        const smsW = sysList.find((x) => x.key === 'Notifications:TestSmsRecipient')?.value ?? '';
        const mailW = sysList.find((x) => x.key === 'Notifications:TestEmailRecipient')?.value ?? '';
        setTestForm((prev) => ({
          ...prev,
          smsRecipient: prev.smsRecipient || smsW,
          emailRecipient: prev.emailRecipient || mailW
        }));
      }
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Failed to load settings', true);
    }
  }

  useEffect(() => {
    void loadTabData();
  }, [subTab]);

  async function toggleService(s: ServiceSettingDto) {
    try {
      await apiRequest(`/api/settings/services/${s.serviceId}?enabled=${!s.status}`, { method: 'PATCH' });
      onToast(`Service '${s.serviceShortName}' is now ${!s.status ? 'ACTIVE' : 'OFF'}`);
      void loadTabData();
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Toggle failed', true);
    }
  }

  async function saveSchedule(s: JobScheduleDto) {
    try {
      await apiRequest(`/api/settings/schedules/${s.jobKey}`, {
        method: 'PUT',
        body: JSON.stringify({
          cronExpression: s.cronExpression,
          triggerDaysCsv: s.triggerDaysCsv,
          runOnMonthEnd: s.runOnMonthEnd,
          isEnabled: s.isEnabled,
          timeZoneId: s.timeZoneId
        })
      });
      onToast(`Updated Hangfire schedule '${s.jobKey}'`);
      void loadTabData();
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Update schedule failed', true);
    }
  }

  async function saveAllSystemSettings() {
    try {
      const items = Object.entries(editedValues).map(([key, value]) => ({ key, value }));
      await apiRequest('/api/settings/system', { method: 'PUT', body: JSON.stringify({ items }) });
      onToast(`Saved ${items.length} system settings & invalidated cache`);
      void loadTabData();
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Save settings failed', true);
    }
  }

  async function addEmailSetting() {
    try {
      await apiRequest('/api/settings/emails', { method: 'POST', body: JSON.stringify(newEmail) });
      onToast(`Added email account ${newEmail.emailName}`);
      setNewEmail({ emailName: '', emailShortName: '', newSmtpPassword: '', status: true });
      void loadTabData();
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Create email failed', true);
    }
  }

  function startEditEmail(e: EmailSettingDto) {
    setEditingEmailId(e.emailId);
    setEditEmailForm({
      emailName: e.emailName,
      emailShortName: e.emailShortName,
      newSmtpPassword: '',
      status: e.status
    });
  }

  async function saveEditEmail(emailId: number) {
    try {
      await apiRequest(`/api/settings/emails/${emailId}`, {
        method: 'PUT',
        body: JSON.stringify(editEmailForm)
      });
      onToast(`Updated email #${emailId} (${editEmailForm.emailName})`);
      setEditingEmailId(null);
      void loadTabData();
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Update email failed', true);
    }
  }

  async function saveTemplate(flexValueId: number) {
    try {
      await apiRequest(`/api/settings/templates/${flexValueId}`, {
        method: 'PUT',
        body: JSON.stringify({ templateText: editedTemplates[flexValueId] ?? '' })
      });
      onToast(`Updated template #${flexValueId}`);
    } catch (err) {
      onToast(err instanceof Error ? err.message : 'Template save failed', true);
    }
  }

  const groupedSystem = systemSettings.reduce<Record<string, SystemSettingDto[]>>((acc, item) => {
    (acc[item.category] ??= []).push(item);
    return acc;
  }, {});

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap gap-2">
        {(
          [
            ['services', 'Service Switches'],
            ['schedules', 'Job Schedules'],
            ['system', 'System & Policies'],
            ['emails', 'Email / SMTP'],
            ['templates', 'SMS Templates'],
            ['audit', 'Audit Trail'],
            ['liveTest', 'Safe Live Test']
          ] as const
        ).map(([k, label]) => (
          <button
            key={k}
            onClick={() => setSubTab(k)}
            className={`rounded-xl px-3.5 py-2 text-xs font-semibold cursor-pointer ${
              subTab === k ? 'bg-sky-600 text-white shadow-xs' : 'bg-white border border-slate-200 text-slate-600 hover:bg-slate-100'
            }`}
          >
            {label}
          </button>
        ))}
      </div>

      {subTab === 'services' && (
        <div className="rounded-2xl border border-slate-200 bg-white shadow-xs overflow-hidden">
          <table className="w-full text-left text-xs">
            <thead className="bg-slate-100 text-[11px] uppercase text-slate-600">
              <tr>
                <th className="px-4 py-3">ID</th>
                <th className="px-4 py-3">Service Name</th>
                <th className="px-4 py-3">Short Key</th>
                <th className="px-4 py-3">Email ID</th>
                <th className="px-4 py-3">Status</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-200">
              {services.map((s) => (
                <tr key={s.serviceId} className="hover:bg-slate-50">
                  <td className="px-4 py-3 text-slate-500">{s.serviceId}</td>
                  <td className="px-4 py-3 font-medium text-slate-900">{s.serviceName}</td>
                  <td className="px-4 py-3 font-mono text-sky-700">{s.serviceShortName}</td>
                  <td className="px-4 py-3 text-slate-600">{s.emailId}</td>
                  <td className="px-4 py-3">
                    <button
                      onClick={() => void toggleService(s)}
                      className={`rounded-full border px-3 py-1 text-xs font-semibold cursor-pointer ${
                        s.status ? 'border-emerald-200 bg-emerald-50 text-emerald-700 hover:bg-emerald-100' : 'border-slate-200 bg-slate-100 text-slate-600 hover:bg-slate-200'
                      }`}
                    >
                      {s.status ? 'Active (Click to Pause)' : 'Paused (Click to Enable)'}
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {subTab === 'schedules' && (
        <div className="space-y-3">
          {schedules.map((s, idx) => (
            <div key={s.jobKey} className="rounded-2xl border border-slate-200 bg-white p-4 shadow-xs grid grid-cols-1 md:grid-cols-6 gap-3 items-end">
              <div className="md:col-span-2">
                <div className="text-sm font-semibold text-slate-900">{s.displayName}</div>
                <div className="text-xs text-slate-500 font-mono">{s.jobKey} ({s.serviceShortName})</div>
              </div>
              <div>
                <label className="block text-[11px] text-slate-500 mb-1">Cron Expression</label>
                <input
                  value={s.cronExpression}
                  onChange={(e) => {
                    const next = [...schedules];
                    next[idx] = { ...s, cronExpression: e.target.value };
                    setSchedules(next);
                  }}
                  className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-mono text-sky-700"
                />
              </div>
              <div>
                <label className="block text-[11px] text-slate-500 mb-1">Trigger Days CSV</label>
                <input
                  value={s.triggerDaysCsv ?? ''}
                  onChange={(e) => {
                    const next = [...schedules];
                    next[idx] = { ...s, triggerDaysCsv: e.target.value };
                    setSchedules(next);
                  }}
                  placeholder="e.g. 11,14,17,24"
                  className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs text-slate-900"
                />
              </div>
              <div className="flex flex-col gap-1.5 text-xs text-slate-700">
                <label className="inline-flex items-center gap-1.5">
                  <input
                    type="checkbox"
                    checked={s.isEnabled}
                    onChange={(e) => {
                      const next = [...schedules];
                      next[idx] = { ...s, isEnabled: e.target.checked };
                      setSchedules(next);
                    }}
                  />
                  Enabled
                </label>
                <label className="inline-flex items-center gap-1.5">
                  <input
                    type="checkbox"
                    checked={s.runOnMonthEnd}
                    onChange={(e) => {
                      const next = [...schedules];
                      next[idx] = { ...s, runOnMonthEnd: e.target.checked };
                      setSchedules(next);
                    }}
                  />
                  Month-End
                </label>
              </div>
              <button onClick={() => void saveSchedule(s)} className="inline-flex items-center justify-center gap-1 rounded-xl bg-sky-600 px-3 py-2 text-xs font-semibold text-white hover:bg-sky-700 cursor-pointer">
                <Save className="h-3.5 w-3.5" />
                Save
              </button>
            </div>
          ))}
        </div>
      )}

      {subTab === 'system' && (
        <div className="space-y-5">
          <div className="flex justify-end">
            <button id="btn-save-system-settings" onClick={() => void saveAllSystemSettings()} className="inline-flex items-center gap-1.5 rounded-xl bg-emerald-600 px-4 py-2 text-xs font-semibold text-white hover:bg-emerald-700 cursor-pointer">
              <Save className="h-3.5 w-3.5" />
              Save All System Settings
            </button>
          </div>
          {Object.entries(groupedSystem).map(([cat, list]) => (
            <div key={cat} className="rounded-2xl border border-slate-200 bg-white p-4 shadow-xs space-y-3">
              <h3 className="text-sm font-bold text-sky-700">{cat}</h3>
              <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                {list.map((item) => (
                  <div key={item.key} className="rounded-xl border border-slate-200 bg-slate-50 p-3">
                    <div className="flex items-center justify-between gap-2 mb-1">
                      <code className="text-xs font-semibold text-slate-900">{item.key}</code>
                      <span className="text-[10px] text-slate-500">{item.dataType}</span>
                    </div>
                    <p className="text-[11px] text-slate-600 mb-2">{item.description}</p>
                    {item.dataType === 'bool' ? (
                      <select
                        value={editedValues[item.key] ?? item.value}
                        onChange={(e) => setEditedValues({ ...editedValues, [item.key]: e.target.value })}
                        className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs text-slate-900"
                      >
                        <option value="true">true</option>
                        <option value="false">false</option>
                      </select>
                    ) : item.dataType === 'text' ? (
                      <textarea
                        rows={2}
                        value={editedValues[item.key] ?? item.value}
                        onChange={(e) => setEditedValues({ ...editedValues, [item.key]: e.target.value })}
                        className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs text-slate-900"
                      />
                    ) : (
                      <input
                        value={editedValues[item.key] ?? item.value}
                        onChange={(e) => setEditedValues({ ...editedValues, [item.key]: e.target.value })}
                        className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs text-slate-900"
                      />
                    )}
                  </div>
                ))}
              </div>
            </div>
          ))}
        </div>
      )}

      {subTab === 'emails' && (
        <div className="space-y-4">
          <div className="rounded-2xl border border-slate-200 bg-white p-4 shadow-xs grid grid-cols-1 sm:grid-cols-4 gap-3">
            <input placeholder="Email Address" value={newEmail.emailName} onChange={(e) => setNewEmail({ ...newEmail, emailName: e.target.value })} className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900" />
            <input placeholder="Short Name" value={newEmail.emailShortName} onChange={(e) => setNewEmail({ ...newEmail, emailShortName: e.target.value })} className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900" />
            <input type="password" placeholder="SMTP App Password" value={newEmail.newSmtpPassword} onChange={(e) => setNewEmail({ ...newEmail, newSmtpPassword: e.target.value })} className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900" />
            <button onClick={() => void addEmailSetting()} className="rounded-lg bg-sky-600 px-3 py-2 text-xs font-semibold text-white hover:bg-sky-700 cursor-pointer">
              Add SMTP Account
            </button>
          </div>
          <div className="rounded-2xl border border-slate-200 bg-white shadow-xs overflow-hidden">
            <table className="w-full text-left text-xs">
              <thead className="bg-slate-100 text-[11px] uppercase text-slate-600">
                <tr>
                  <th className="px-4 py-3">ID</th>
                  <th className="px-4 py-3">Email</th>
                  <th className="px-4 py-3">Short Name</th>
                  <th className="px-4 py-3">SMTP Password</th>
                  <th className="px-4 py-3">Status</th>
                  <th className="px-4 py-3 text-right">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-200">
                {emails.map((e) => {
                  const isEditing = editingEmailId === e.emailId;
                  return (
                    <tr key={e.emailId} className="hover:bg-slate-50">
                      <td className="px-4 py-2.5 text-slate-500">{e.emailId}</td>
                      <td className="px-4 py-2.5 text-slate-900">
                        {isEditing ? (
                          <input
                            value={editEmailForm.emailName}
                            onChange={(ev) => setEditEmailForm({ ...editEmailForm, emailName: ev.target.value })}
                            className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1 text-xs text-slate-900"
                          />
                        ) : (
                          e.emailName
                        )}
                      </td>
                      <td className="px-4 py-2.5 text-slate-600">
                        {isEditing ? (
                          <input
                            value={editEmailForm.emailShortName}
                            onChange={(ev) => setEditEmailForm({ ...editEmailForm, emailShortName: ev.target.value })}
                            className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1 text-xs text-slate-900"
                          />
                        ) : (
                          e.emailShortName
                        )}
                      </td>
                      <td className="px-4 py-2.5 text-slate-500">
                        {isEditing ? (
                          <input
                            type="password"
                            placeholder="Blank = keep existing"
                            value={editEmailForm.newSmtpPassword}
                            onChange={(ev) => setEditEmailForm({ ...editEmailForm, newSmtpPassword: ev.target.value })}
                            className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1 text-xs text-slate-900"
                          />
                        ) : e.hasSmtpPassword ? (
                          'Configured (Masked)'
                        ) : (
                          'Missing'
                        )}
                      </td>
                      <td className="px-4 py-2.5">
                        {isEditing ? (
                          <label className="inline-flex items-center gap-1.5 text-xs text-slate-700">
                            <input
                              type="checkbox"
                              checked={editEmailForm.status}
                              onChange={(ev) => setEditEmailForm({ ...editEmailForm, status: ev.target.checked })}
                            />
                            {editEmailForm.status ? 'Active' : 'Inactive'}
                          </label>
                        ) : (
                          <span className={e.status ? 'text-emerald-700 font-medium' : 'text-slate-400'}>
                            {e.status ? 'Active' : 'Inactive'}
                          </span>
                        )}
                      </td>
                      <td className="px-4 py-2.5 text-right whitespace-nowrap">
                        {isEditing ? (
                          <div className="inline-flex gap-1.5">
                            <button
                              id={`btn-save-email-${e.emailId}`}
                              onClick={() => void saveEditEmail(e.emailId)}
                              className="inline-flex items-center gap-1 rounded-lg bg-emerald-600 px-2.5 py-1 text-xs font-semibold text-white hover:bg-emerald-700 cursor-pointer"
                            >
                              <Save className="h-3 w-3" />
                              Save
                            </button>
                            <button
                              onClick={() => setEditingEmailId(null)}
                              className="inline-flex items-center gap-1 rounded-lg border border-slate-300 bg-white px-2 py-1 text-xs text-slate-700 hover:bg-slate-100 cursor-pointer"
                            >
                              <X className="h-3 w-3" />
                              Cancel
                            </button>
                          </div>
                        ) : (
                          <button
                            id={`btn-edit-email-${e.emailId}`}
                            onClick={() => startEditEmail(e)}
                            className="inline-flex items-center gap-1 rounded-lg border border-slate-300 bg-white px-2.5 py-1 text-xs text-sky-700 hover:bg-slate-100 cursor-pointer"
                          >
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

      {subTab === 'templates' && (
        <div className="space-y-3">
          {templates.map((t) => (
            <div key={t.flexValueId} className="rounded-2xl border border-slate-200 bg-white p-4 shadow-xs space-y-2">
              <div className="flex items-center justify-between">
                <div>
                  <span className="text-sm font-semibold text-slate-900">{t.flexValue}</span>
                  <span className="ml-2 font-mono text-xs text-sky-700">{t.flexShortValue}</span>
                </div>
                <button onClick={() => void saveTemplate(t.flexValueId)} className="inline-flex items-center gap-1 rounded-lg bg-sky-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-sky-700 cursor-pointer">
                  <Save className="h-3 w-3" />
                  Save
                </button>
              </div>
              <textarea
                rows={2}
                value={editedTemplates[t.flexValueId] ?? ''}
                onChange={(e) => setEditedTemplates({ ...editedTemplates, [t.flexValueId]: e.target.value })}
                className="w-full rounded-lg border border-slate-300 bg-slate-50 px-3 py-2 text-xs text-slate-900"
              />
            </div>
          ))}
        </div>
      )}

      {subTab === 'audit' && audits && (
        <div className="rounded-2xl border border-slate-200 bg-white shadow-xs overflow-hidden">
          <table className="w-full text-left text-xs">
            <thead className="bg-slate-100 text-[11px] uppercase text-slate-600">
              <tr>
                <th className="px-4 py-3">Time</th>
                <th className="px-4 py-3">Actor</th>
                <th className="px-4 py-3">Action</th>
                <th className="px-4 py-3">Entity</th>
                <th className="px-4 py-3">Key</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-200">
              {audits.items.map((a) => (
                <tr key={a.auditId} className="hover:bg-slate-50">
                  <td className="px-4 py-2.5 text-slate-500">{a.createdAt.slice(0, 19).replace('T', ' ')}</td>
                  <td className="px-4 py-2.5 text-sky-700">{a.actor}</td>
                  <td className="px-4 py-2.5 text-slate-900">{a.action}</td>
                  <td className="px-4 py-2.5 text-slate-600">{a.entityName}</td>
                  <td className="px-4 py-2.5 font-mono text-slate-600">{a.entityKey}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {subTab === 'liveTest' && (
        <div className="space-y-4">
          <div className="rounded-2xl border border-amber-200 bg-amber-50 p-4 text-xs text-amber-900">
            Single-Shot Whitelist Test: Dispatches at most <strong>1 SMS</strong> and/or <strong>1 Email</strong> only to recipients configured in <code className="font-mono">Notifications:TestSmsRecipient</code> / <code className="font-mono">Notifications:TestEmailRecipient</code>, while keeping <code className="font-mono">DryRunMode</code> ON for all scheduled background jobs.
          </div>

          <div className="rounded-2xl border border-slate-200 bg-white p-4 shadow-xs grid grid-cols-1 md:grid-cols-2 gap-4">
            <div className="space-y-3">
              <label className="inline-flex items-center gap-2 text-xs font-semibold text-slate-900">
                <input
                  type="checkbox"
                  checked={testForm.sendSms}
                  onChange={(e) => setTestForm({ ...testForm, sendSms: e.target.checked })}
                />
                Send 1 Test SMS
              </label>
              <input
                placeholder="Whitelisted Test SMS Number"
                value={testForm.smsRecipient}
                onChange={(e) => setTestForm({ ...testForm, smsRecipient: e.target.value })}
                className="w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900"
              />
              <input
                placeholder="Optional custom 1-time SMS text"
                value={testForm.smsMessage}
                onChange={(e) => setTestForm({ ...testForm, smsMessage: e.target.value })}
                className="w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900"
              />
            </div>

            <div className="space-y-3">
              <label className="inline-flex items-center gap-2 text-xs font-semibold text-slate-900">
                <input
                  type="checkbox"
                  checked={testForm.sendEmail}
                  onChange={(e) => setTestForm({ ...testForm, sendEmail: e.target.checked })}
                />
                Send 1 Test Email
              </label>
              <input
                placeholder="Whitelisted Test Email Address"
                value={testForm.emailRecipient}
                onChange={(e) => setTestForm({ ...testForm, emailRecipient: e.target.value })}
                className="w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900"
              />
              <select
                value={testForm.emailSettingId}
                onChange={(e) => setTestForm({ ...testForm, emailSettingId: e.target.value })}
                className="w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900"
              >
                <option value="">Auto (Try Active SMTP Accounts)</option>
                {emails.filter((x) => x.status).map((x) => (
                  <option key={x.emailId} value={String(x.emailId)}>
                    #{x.emailId} — {x.emailName} ({x.emailShortName})
                  </option>
                ))}
              </select>
              <input
                placeholder="Optional custom Email subject"
                value={testForm.emailSubject}
                onChange={(e) => setTestForm({ ...testForm, emailSubject: e.target.value })}
                className="w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-xs text-slate-900"
              />
            </div>

            <div className="md:col-span-2 flex flex-wrap items-center justify-between gap-3">
              <div className="flex flex-wrap gap-4">
                <label className="inline-flex items-center gap-2 text-xs text-sky-700 font-medium">
                  <input
                    type="checkbox"
                    checked={testForm.useActualData}
                    onChange={(e) => setTestForm({ ...testForm, useActualData: e.target.checked })}
                  />
                  Include Actual Database Data (Collection Tables + Due Summary + DueList.csv)
                </label>
                <label className="inline-flex items-center gap-2 text-xs text-emerald-700 font-medium">
                  <input
                    id="chk-simulate-only"
                    type="checkbox"
                    checked={testForm.simulateOnly}
                    onChange={(e) => setTestForm({ ...testForm, simulateOnly: e.target.checked })}
                  />
                  Simulate Only (Dry-Run — 0 SMS/SMTP Balance Used)
                </label>
              </div>
              <button
                id="btn-send-safe-test"
                disabled={testRunning}
                onClick={async () => {
                  setTestRunning(true);
                  try {
                    const res = await apiRequest<SingleTestNotificationResult>('/api/settings/test-notifications', {
                      method: 'POST',
                      body: JSON.stringify({
                        sendSms: testForm.sendSms,
                        sendEmail: testForm.sendEmail,
                        useActualData: testForm.useActualData,
                        simulateOnly: testForm.simulateOnly,
                        smsRecipient: testForm.smsRecipient || null,
                        smsMessage: testForm.smsMessage || null,
                        emailRecipient: testForm.emailRecipient || null,
                        emailSubject: testForm.emailSubject || null,
                        emailSettingId: testForm.emailSettingId ? Number(testForm.emailSettingId) : null
                      })
                    });
                    setTestResult(res);
                    onToast(testForm.simulateOnly ? 'Simulated test completed (0 balance used)' : 'Single-shot test dispatch completed');
                  } catch (err) {
                    onToast(err instanceof Error ? err.message : 'Test dispatch failed', true);
                  } finally {
                    setTestRunning(false);
                  }
                }}
                className="inline-flex items-center gap-1.5 rounded-xl bg-amber-500 px-4 py-2 text-xs font-semibold text-white hover:bg-amber-600 cursor-pointer disabled:opacity-60"
              >
                <Send className="h-3.5 w-3.5" />
                {testRunning ? 'Sending Once...' : 'Send 1-Time Safe Test'}
              </button>
            </div>
          </div>

          {testResult && (
            <pre className="rounded-2xl border border-slate-200 bg-slate-50 p-4 text-xs text-slate-800 overflow-x-auto">
              {JSON.stringify(testResult, null, 2)}
            </pre>
          )}
        </div>
      )}
    </div>
  );
}
