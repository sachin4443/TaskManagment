import { useEffect, useState } from 'react';
import { api } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { useSite } from '../context/SiteContext';
import { useToast } from '../context/ToastContext';
import { useAsync } from '../components/hooks';
import { ErrorAlert, Modal, PageHeader, Pagination, Spinner, SubmitButton } from '../components/ui';
import { formatDate } from '../utils/format';

const LOG_COLORS = { Sent: 'success', Failed: 'danger', Skipped: 'secondary', Queued: 'info' };

function SmtpForm({ initial, canEdit, onSaved }) {
  const toast = useToast();
  const [form, setForm] = useState({ ...initial, smtpPassword: '' });
  const [changePw, setChangePw] = useState(false);
  const [busy, setBusy] = useState(false);
  const [testTo, setTestTo] = useState('');
  const [testing, setTesting] = useState(false);
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e.target.type === 'checkbox' ? e.target.checked : e.target.type === 'number' ? Number(e.target.value) : e.target.value }));

  const submit = async (e) => {
    e.preventDefault();
    setBusy(true);
    try {
      const body = { ...form, smtpPassword: changePw ? form.smtpPassword : null };
      const saved = await api.put('/settings/email', body);
      setForm({ ...saved, smtpPassword: '' });
      setChangePw(false);
      toast.success('Email settings saved.');
      onSaved?.();
    } catch (err) { toast.error(err.message); } finally { setBusy(false); }
  };
  const test = async () => {
    setTesting(true);
    try { toast.success((await api.post('/settings/email/test', { to: testTo })).message); onSaved?.(); }
    catch (err) { toast.error(err.message); } finally { setTesting(false); }
  };

  return (
    <form onSubmit={submit}>
      <fieldset disabled={!canEdit}>
        <div className="card mb-3">
          <div className="card-header d-flex justify-content-between align-items-center">
            <span>SMTP server</span>
            <div className="form-check form-switch mb-0">
              <input className="form-check-input" type="checkbox" id="em-enabled" checked={form.enabled} onChange={set('enabled')} />
              <label className="form-check-label" htmlFor="em-enabled">{form.enabled ? 'Email delivery on' : 'Email delivery off'}</label>
            </div>
          </div>
          <div className="card-body row g-3">
            <div className="col-md-6"><label className="form-label" htmlFor="em-host">SMTP host</label><input id="em-host" className="form-control" value={form.smtpHost || ''} onChange={set('smtpHost')} placeholder="smtp.example.com" /></div>
            <div className="col-6 col-md-3"><label className="form-label" htmlFor="em-port">Port</label><input id="em-port" type="number" className="form-control" min={1} max={65535} value={form.smtpPort} onChange={set('smtpPort')} /></div>
            <div className="col-6 col-md-3"><label className="form-label" htmlFor="em-sec">Security</label>
              <select id="em-sec" className="form-select" value={form.security} onChange={set('security')}>
                <option value="StartTls">STARTTLS</option><option value="SslOnConnect">SSL/TLS</option><option value="Auto">Auto</option><option value="None">None</option>
              </select></div>
            <div className="col-md-6"><label className="form-label" htmlFor="em-user">Username</label><input id="em-user" className="form-control" value={form.smtpUserName || ''} onChange={set('smtpUserName')} autoComplete="off" /></div>
            <div className="col-md-6"><label className="form-label" htmlFor="em-pw">Password</label>
              {changePw ? (
                <input id="em-pw" type="password" className="form-control" value={form.smtpPassword} onChange={set('smtpPassword')} autoComplete="new-password" placeholder="Leave empty to clear" />
              ) : (
                <div className="input-group">
                  <input id="em-pw" className="form-control" disabled value={initial.hasPassword ? '••••••••' : 'Not set'} />
                  <button type="button" className="btn btn-outline-secondary" onClick={() => setChangePw(true)}>Change</button>
                </div>
              )}
              <div className="form-text">Stored encrypted and never shown again.</div>
            </div>
          </div>
        </div>
        <div className="card mb-3">
          <div className="card-header">Sender & recipients</div>
          <div className="card-body row g-3">
            <div className="col-md-6"><label className="form-label" htmlFor="em-sname">Sender name</label><input id="em-sname" className="form-control" value={form.senderName} onChange={set('senderName')} required /></div>
            <div className="col-md-6"><label className="form-label" htmlFor="em-semail">Sender email</label><input id="em-semail" type="email" className="form-control" value={form.senderEmail || ''} onChange={set('senderEmail')} /></div>
            <div className="col-md-6"><label className="form-label" htmlFor="em-reply">Reply-to</label><input id="em-reply" type="email" className="form-control" value={form.replyToEmail || ''} onChange={set('replyToEmail')} /></div>
            <div className="col-md-6"><label className="form-label" htmlFor="em-url">Application URL (used in email links)</label><input id="em-url" type="url" className="form-control" value={form.publicBaseUrl || ''} onChange={set('publicBaseUrl')} placeholder="https://todo.example.com" /></div>
            <div className="col-md-6"><label className="form-label" htmlFor="em-admins">Admin recipients</label><textarea id="em-admins" className="form-control" rows={2} value={form.adminRecipients || ''} onChange={set('adminRecipients')} placeholder="admin@example.com, hr@example.com" /><div className="form-text">Receive admin alerts such as new registrations.</div></div>
            <div className="col-md-6"><label className="form-label" htmlFor="em-cc">Default CC (all emails)</label><textarea id="em-cc" className="form-control" rows={2} value={form.defaultCc || ''} onChange={set('defaultCc')} /></div>
          </div>
        </div>
        <div className="card mb-3">
          <div className="card-header">Deadline reminders & overdue alerts</div>
          <div className="card-body row g-3">
            <div className="col-md-6">
              <div className="form-check form-switch mb-2"><input className="form-check-input" type="checkbox" id="em-rem" checked={form.remindersEnabled} onChange={set('remindersEnabled')} /><label className="form-check-label" htmlFor="em-rem">Upcoming deadline reminders</label></div>
              <div className="row g-2">
                <div className="col-6"><label className="form-label small" htmlFor="em-days">Days before due</label><input id="em-days" type="number" min={0} max={30} className="form-control" value={form.reminderDaysBefore} onChange={set('reminderDaysBefore')} /></div>
                <div className="col-6"><label className="form-label small" htmlFor="em-rep">Repeat every (hours)</label><input id="em-rep" type="number" min={1} max={720} className="form-control" value={form.reminderRepeatHours} onChange={set('reminderRepeatHours')} /></div>
              </div>
            </div>
            <div className="col-md-6">
              <div className="form-check form-switch mb-2"><input className="form-check-input" type="checkbox" id="em-ovd" checked={form.overdueAlertsEnabled} onChange={set('overdueAlertsEnabled')} /><label className="form-check-label" htmlFor="em-ovd">Overdue alerts</label></div>
              <div className="col-6"><label className="form-label small" htmlFor="em-orep">Repeat every (hours)</label><input id="em-orep" type="number" min={1} max={720} className="form-control" value={form.overdueRepeatHours} onChange={set('overdueRepeatHours')} /></div>
            </div>
            <div className="col-12 small text-secondary">Reminders create in-app notifications and, when email delivery and the event are enabled, send emails.</div>
          </div>
        </div>
      </fieldset>
      {canEdit && (
        <div className="d-flex flex-wrap gap-2 justify-content-between align-items-center">
          <div className="input-group w-auto">
            <input type="email" className="form-control" placeholder="test@example.com" value={testTo} onChange={(e) => setTestTo(e.target.value)} aria-label="Test recipient" />
            <button type="button" className="btn btn-outline-secondary" onClick={test} disabled={!testTo || testing}>{testing && <span className="spinner-border spinner-border-sm me-1" />}Send test</button>
          </div>
          <SubmitButton busy={busy}>Save settings</SubmitButton>
        </div>
      )}
    </form>
  );
}

function TemplatesTab({ canEdit }) {
  const toast = useToast();
  const { data, loading, error, reload } = useAsync(() => api.get('/settings/email/templates'), []);
  const [editing, setEditing] = useState(null);
  const [busy, setBusy] = useState(false);

  const toggle = async (t) => {
    try { await api.put(`/settings/email/templates/${t.eventKey}`, { ...t, isEnabled: !t.isEnabled }); reload(); }
    catch (e) { toast.error(e.message); }
  };
  const save = async () => {
    setBusy(true);
    try { await api.put(`/settings/email/templates/${editing.eventKey}`, editing); toast.success('Template saved.'); setEditing(null); reload(); }
    catch (e) { toast.error(e.message); } finally { setBusy(false); }
  };
  const reset = async () => {
    setBusy(true);
    try { setEditing(await api.post(`/settings/email/templates/${editing.eventKey}/reset`)); toast.info('Template reset to default.'); reload(); }
    catch (e) { toast.error(e.message); } finally { setBusy(false); }
  };

  if (loading && !data) return <Spinner />;
  return (
    <>
      <ErrorAlert error={error} onRetry={reload} />
      <div className="card">
        <div className="list-group list-group-flush">
          {data?.map((t) => (
            <div key={t.eventKey} className="list-group-item d-flex flex-wrap align-items-center gap-3">
              <div className="form-check form-switch mb-0">
                <input className="form-check-input" type="checkbox" id={`tpl-${t.eventKey}`} checked={t.isEnabled} disabled={!canEdit} onChange={() => toggle(t)} aria-label={`Enable ${t.name}`} />
              </div>
              <div className="flex-grow-1 min-w-0">
                <div className="fw-medium">{t.name}</div>
                <div className="small text-secondary">{t.description}</div>
                {(t.cc || t.extraRecipients) && <div className="small text-secondary">{t.extraRecipients && <>+To: {t.extraRecipients} </>}{t.cc && <>CC: {t.cc}</>}</div>}
              </div>
              <button className="btn btn-sm btn-outline-primary" onClick={() => setEditing({ ...t })}>{canEdit ? 'Edit' : 'View'}</button>
            </div>
          ))}
        </div>
      </div>
      <Modal show={!!editing} size="xl" title={editing?.name} onClose={() => setEditing(null)}
        footer={canEdit && <><button className="btn btn-outline-secondary me-auto" onClick={reset} disabled={busy}>Reset to default</button><button className="btn btn-light" onClick={() => setEditing(null)}>Cancel</button><button className="btn btn-primary" onClick={save} disabled={busy}>Save</button></>}>
        {editing && (
          <fieldset disabled={!canEdit}>
            <div className="form-check form-switch mb-3"><input className="form-check-input" type="checkbox" id="tpl-en" checked={editing.isEnabled} onChange={(e) => setEditing({ ...editing, isEnabled: e.target.checked })} /><label className="form-check-label" htmlFor="tpl-en">Send this email</label></div>
            <div className="row g-3 mb-3">
              <div className="col-md-6"><label className="form-label" htmlFor="tpl-to">Additional recipients</label><input id="tpl-to" className="form-control" value={editing.extraRecipients || ''} onChange={(e) => setEditing({ ...editing, extraRecipients: e.target.value })} placeholder="comma-separated" /></div>
              <div className="col-md-6"><label className="form-label" htmlFor="tpl-cc">CC</label><input id="tpl-cc" className="form-control" value={editing.cc || ''} onChange={(e) => setEditing({ ...editing, cc: e.target.value })} placeholder="comma-separated" /></div>
            </div>
            <label className="form-label" htmlFor="tpl-subj">Subject</label>
            <input id="tpl-subj" className="form-control mb-3" value={editing.subject} onChange={(e) => setEditing({ ...editing, subject: e.target.value })} />
            <div className="row g-3">
              <div className="col-lg-6">
                <label className="form-label" htmlFor="tpl-body">Body (HTML)</label>
                <textarea id="tpl-body" className="form-control font-monospace small" rows={14} value={editing.body} onChange={(e) => setEditing({ ...editing, body: e.target.value })} />
                <div className="small mt-2">Placeholders: {editing.placeholders.map((p) => <code key={p} className="me-1">{`{{${p}}}`}</code>)}</div>
              </div>
              <div className="col-lg-6">
                <div className="form-label">Preview</div>
                <iframe title="Email preview" className="email-preview" sandbox="" srcDoc={editing.body} />
              </div>
            </div>
          </fieldset>
        )}
      </Modal>
    </>
  );
}

function LogsTab({ refreshKey }) {
  const [page, setPage] = useState(1);
  const [status, setStatus] = useState('');
  const { data, loading, error, reload } = useAsync(() => api.get('/settings/email/logs', { page, status, pageSize: 25 }), [page, status, refreshKey]);
  return (
    <>
      <div className="d-flex gap-2 mb-2">
        <select className="form-select form-select-sm w-auto" value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }} aria-label="Status">
          <option value="">All</option><option>Sent</option><option>Failed</option><option>Skipped</option><option>Queued</option>
        </select>
        <button className="btn btn-sm btn-light" onClick={reload}><i className="bi bi-arrow-clockwise" /> Refresh</button>
      </div>
      <ErrorAlert error={error} />
      <div className="card">
        {loading && !data ? <Spinner /> : (
          <div className="table-responsive">
            <table className="table table-sm align-middle mb-0">
              <thead><tr><th>Time</th><th>Event</th><th>To</th><th>Subject</th><th>Status</th></tr></thead>
              <tbody>
                {data?.items.map((l) => (
                  <tr key={l.id}>
                    <td className="small text-nowrap">{formatDate(l.createdAt)}</td><td className="small">{l.eventKey}</td>
                    <td className="small text-break">{l.to}{l.cc && <div className="text-secondary">CC: {l.cc}</div>}</td>
                    <td className="small">{l.subject}</td>
                    <td><span className={`badge badge-soft-${LOG_COLORS[l.status]}`}>{l.status}</span>{l.error && <div className="small text-secondary">{l.error}</div>}</td>
                  </tr>
                ))}
                {data?.items.length === 0 && <tr><td colSpan={5} className="text-center text-secondary py-4">No emails yet</td></tr>}
              </tbody>
            </table>
          </div>
        )}
      </div>
      {data && <Pagination page={page} pageSize={data.pageSize} total={data.total} onChange={setPage} />}
    </>
  );
}

export function EmailSettingsPage() {
  const { can } = useAuth();
  const [tab, setTab] = useState('smtp');
  const [logKey, setLogKey] = useState(0);
  const { data, loading, error, reload } = useAsync(() => api.get('/settings/email'), []);
  const canEdit = can('EmailSettings', 'Edit');
  return (
    <>
      <PageHeader title="Email Settings" icon="bi-envelope-at" subtitle="SMTP, sender, templates, recipients and per-event switches" />
      <ul className="nav nav-tabs mb-3">
        {[['smtp', 'Configuration'], ['templates', 'Events & templates'], ['logs', 'Email log']].map(([k, l]) => (
          <li className="nav-item" key={k}><button className={`nav-link ${tab === k ? 'active' : ''}`} onClick={() => setTab(k)}>{l}</button></li>
        ))}
      </ul>
      <ErrorAlert error={error} onRetry={reload} />
      {tab === 'smtp' && (loading && !data ? <Spinner /> : data && <SmtpForm key={JSON.stringify(data)} initial={data} canEdit={canEdit} onSaved={() => { reload(); setLogKey((k) => k + 1); }} />)}
      {tab === 'templates' && <TemplatesTab canEdit={canEdit} />}
      {tab === 'logs' && <LogsTab refreshKey={logKey} />}
    </>
  );
}

function BrandingUpload({ label, kind, has, url, onChanged, hint }) {
  const toast = useToast();
  const [busy, setBusy] = useState(false);
  const upload = async (file) => {
    if (!file) return;
    const fd = new FormData();
    fd.append('file', file);
    setBusy(true);
    try { await api.post(`/settings/site/${kind}`, fd); toast.success(`${label} updated.`); onChanged(); }
    catch (e) { toast.error(e.message); } finally { setBusy(false); }
  };
  const remove = async () => {
    setBusy(true);
    try { await api.del(`/settings/site/${kind}`); toast.success(`${label} removed.`); onChanged(); }
    catch (e) { toast.error(e.message); } finally { setBusy(false); }
  };
  return (
    <div className="d-flex align-items-center gap-3">
      <div className="branding-preview">{has ? <img src={url} alt={label} /> : <i className="bi bi-image text-secondary fs-3" />}</div>
      <div>
        <div className="fw-medium">{label}</div>
        <div className="small text-secondary mb-2">{hint}</div>
        <label className="btn btn-sm btn-outline-primary mb-0">
          {busy ? <span className="spinner-border spinner-border-sm" /> : 'Upload'}
          <input type="file" hidden accept=".png,.jpg,.jpeg,.gif,.webp,.ico" onChange={(e) => { upload(e.target.files[0]); e.target.value = ''; }} />
        </label>
        {has && <button className="btn btn-sm btn-link text-danger" onClick={remove} disabled={busy}>Remove</button>}
      </div>
    </div>
  );
}

export function SiteSettingsPage() {
  const { can } = useAuth();
  const { site, logoUrl, reload } = useSite();
  const toast = useToast();
  const canEdit = can('SiteSettings', 'Edit');
  const [form, setForm] = useState({ appName: site.appName, footerText: site.footerText, allowSelfRegistration: site.allowSelfRegistration });
  const [busy, setBusy] = useState(false);
  useEffect(() => { setForm({ appName: site.appName, footerText: site.footerText, allowSelfRegistration: site.allowSelfRegistration }); }, [site]);

  const submit = async (e) => {
    e.preventDefault();
    setBusy(true);
    try { await api.put('/settings/site', form); await reload(); toast.success('Site settings saved.'); }
    catch (err) { toast.error(err.message); } finally { setBusy(false); }
  };

  return (
    <>
      <PageHeader title="Site Settings" icon="bi-palette" subtitle="Branding and general options" />
      <div className="row g-3">
        <div className="col-lg-7">
          <form className="card" onSubmit={submit}>
            <div className="card-header">General</div>
            <fieldset className="card-body" disabled={!canEdit}>
              <div className="mb-3"><label className="form-label" htmlFor="site-name">Application name</label>
                <input id="site-name" className="form-control" value={form.appName} onChange={(e) => setForm({ ...form, appName: e.target.value })} required maxLength={100} /></div>
              <div className="mb-3"><label className="form-label" htmlFor="site-footer">Footer text</label>
                <input id="site-footer" className="form-control" value={form.footerText} onChange={(e) => setForm({ ...form, footerText: e.target.value })} maxLength={300} /></div>
              <div className="form-check form-switch">
                <input className="form-check-input" type="checkbox" id="site-reg" checked={form.allowSelfRegistration} onChange={(e) => setForm({ ...form, allowSelfRegistration: e.target.checked })} />
                <label className="form-check-label" htmlFor="site-reg">Allow self-registration (requires admin approval)</label>
              </div>
            </fieldset>
            {canEdit && <div className="card-footer bg-white text-end"><SubmitButton busy={busy}>Save</SubmitButton></div>}
          </form>
        </div>
        <div className="col-lg-5">
          <div className="card">
            <div className="card-header">Branding</div>
            <div className="card-body d-grid gap-4">
              {canEdit ? (
                <>
                  <BrandingUpload label="Logo" kind="logo" has={site.hasLogo} url={logoUrl} onChanged={reload} hint="PNG/JPG/WEBP, max 2 MB. Shown in the sidebar and login page." />
                  <BrandingUpload label="Favicon" kind="favicon" has={site.hasFavicon} url={site.hasFavicon ? `/api/settings/site/favicon?v=${Date.now()}` : null} onChanged={reload} hint="ICO/PNG, max 512 KB. Square images work best." />
                </>
              ) : <span className="text-secondary small">You can view but not change branding.</span>}
            </div>
          </div>
        </div>
      </div>
    </>
  );
}
