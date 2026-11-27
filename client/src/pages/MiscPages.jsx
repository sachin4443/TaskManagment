import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { api } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { useToast } from '../context/ToastContext';
import { useAsync, useDebounced } from '../components/hooks';
import { notificationIcon } from '../components/NotificationBell';
import { Avatar, EmptyState, ErrorAlert, PageHeader, Pagination, Spinner, SubmitButton } from '../components/ui';
import { formatDate, passwordProblems, relativeTime } from '../utils/format';
import { PasswordInput } from './AuthPages';

export function AuditLogsPage() {
  const { can } = useAuth();
  const toast = useToast();
  const [search, setSearch] = useState('');
  const [entityType, setEntityType] = useState('');
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [page, setPage] = useState(1);
  const q = useDebounced(search);
  const types = useAsync(() => api.get('/audit-logs/entity-types'), []);
  const params = { search: q, entityType, from: from ? new Date(from).toISOString() : '', to: to ? new Date(`${to}T23:59:59`).toISOString() : '' };
  const { data, loading, error, reload } = useAsync(() => api.get('/audit-logs', { ...params, page, pageSize: 50 }), [q, entityType, from, to, page]);
  const exportLogs = () => api.download('/audit-logs/export', params, 'audit-log.xlsx').catch((e) => toast.error(e.message));

  return (
    <>
      <PageHeader title="Audit Logs" icon="bi-journal-text" subtitle="Administrative and task activity trail">
        {can('AuditLogs', 'Export') && <button className="btn btn-outline-secondary btn-sm" onClick={exportLogs}><i className="bi bi-download me-1" />Export</button>}
      </PageHeader>
      <div className="card mb-3"><div className="card-body row g-2">
        <div className="col-md-4"><input className="form-control" placeholder="Search action, details or user" value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} aria-label="Search" /></div>
        <div className="col-md-3"><select className="form-select" value={entityType} onChange={(e) => { setEntityType(e.target.value); setPage(1); }} aria-label="Entity type">
          <option value="">All entities</option>{(types.data || []).map((t) => <option key={t}>{t}</option>)}</select></div>
        <div className="col-6 col-md-2"><input type="date" className="form-control" value={from} onChange={(e) => { setFrom(e.target.value); setPage(1); }} aria-label="From date" /></div>
        <div className="col-6 col-md-2"><input type="date" className="form-control" value={to} onChange={(e) => { setTo(e.target.value); setPage(1); }} aria-label="To date" /></div>
      </div></div>
      <ErrorAlert error={error} onRetry={reload} />
      <div className="card">
        {loading && !data ? <Spinner /> : data?.items.length === 0 ? <EmptyState icon="bi-journal" title="No entries" /> : data && (
          <div className="table-responsive">
            <table className="table table-sm table-hover align-middle mb-0">
              <thead><tr><th>Time</th><th>User</th><th>Action</th><th>Entity</th><th>Details</th><th className="d-none d-lg-table-cell">IP</th></tr></thead>
              <tbody>
                {data.items.map((l) => (
                  <tr key={l.id}>
                    <td className="small text-nowrap" title={formatDate(l.createdAt)}>{formatDate(l.createdAt)}</td>
                    <td className="small">{l.userName || <span className="text-secondary">System</span>}</td>
                    <td><code className="small">{l.action}</code></td>
                    <td className="small">{l.entityType === 'Task' && l.entityId ? <Link to={`/tasks/${l.entityId}`}>Task #{l.entityId}</Link> : `${l.entityType}${l.entityId ? ` #${l.entityId}` : ''}`}</td>
                    <td className="small text-break">{l.details}</td>
                    <td className="small text-secondary d-none d-lg-table-cell">{l.ipAddress}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
      {data && <Pagination page={page} pageSize={data.pageSize} total={data.total} onChange={setPage} />}
    </>
  );
}

export function NotificationsPage() {
  const navigate = useNavigate();
  const [page, setPage] = useState(1);
  const [unreadOnly, setUnreadOnly] = useState(false);
  const { data, loading, error, reload } = useAsync(() => api.get('/notifications', { page, unreadOnly, pageSize: 20 }), [page, unreadOnly]);
  const open = async (n) => {
    if (!n.isRead) await api.post(`/notifications/${n.id}/read`).catch(() => {});
    if (n.taskId) navigate(`/tasks/${n.taskId}`); else reload();
  };
  return (
    <>
      <PageHeader title="Notifications" icon="bi-bell">
        <div className="form-check form-switch align-self-center me-2">
          <input className="form-check-input" type="checkbox" id="n-unread" checked={unreadOnly} onChange={(e) => { setUnreadOnly(e.target.checked); setPage(1); }} />
          <label className="form-check-label small" htmlFor="n-unread">Unread only</label>
        </div>
        <button className="btn btn-outline-secondary btn-sm" onClick={async () => { await api.post('/notifications/read-all'); reload(); }}>Mark all read</button>
      </PageHeader>
      <ErrorAlert error={error} onRetry={reload} />
      <div className="card">
        {loading && !data ? <Spinner /> : data?.items.length === 0 ? <EmptyState icon="bi-bell-slash" title="No notifications" /> : (
          <div className="list-group list-group-flush">
            {data?.items.map((n) => (
              <button key={n.id} className={`list-group-item list-group-item-action d-flex gap-3 ${n.isRead ? '' : 'unread-row'}`} onClick={() => open(n)}>
                <i className={`bi ${notificationIcon(n.type)} fs-5`} />
                <div className="flex-grow-1 text-start min-w-0">
                  <div className="d-flex justify-content-between gap-2"><span className="fw-medium">{n.title}</span><small className="text-secondary text-nowrap">{relativeTime(n.createdAt)}</small></div>
                  <div className="small text-secondary text-break">{n.message}</div>
                </div>
                {!n.isRead && <span className="unread-dot" aria-label="Unread" />}
              </button>
            ))}
          </div>
        )}
      </div>
      {data && <Pagination page={page} pageSize={data.pageSize} total={data.total} onChange={setPage} />}
    </>
  );
}

export function ProfilePage() {
  const { user, setUser, acceptLogin } = useAuth();
  const toast = useToast();
  const [profile, setProfile] = useState({ name: user.name, mobile: user.mobile || '' });
  const [pw, setPw] = useState({ currentPassword: '', newPassword: '', confirm: '' });
  const [busy, setBusy] = useState('');

  const saveProfile = async (e) => {
    e.preventDefault();
    setBusy('profile');
    try { setUser(await api.put('/auth/me', { name: profile.name, mobile: profile.mobile || null })); toast.success('Profile updated.'); }
    catch (err) { toast.error(err.message); } finally { setBusy(''); }
  };
  const changePassword = async (e) => {
    e.preventDefault();
    if (passwordProblems(pw.newPassword).length) return toast.error('New password does not meet the policy.');
    if (pw.newPassword !== pw.confirm) return toast.error('Passwords do not match.');
    setBusy('pw');
    try {
      acceptLogin(await api.post('/auth/change-password', { currentPassword: pw.currentPassword, newPassword: pw.newPassword }));
      setPw({ currentPassword: '', newPassword: '', confirm: '' });
      toast.success('Password changed. Other sessions were signed out.');
    } catch (err) { toast.error(err.message); } finally { setBusy(''); }
  };

  return (
    <>
      <PageHeader title="My profile" icon="bi-person" />
      <div className="row g-3">
        <div className="col-lg-6">
          <form className="card h-100" onSubmit={saveProfile}>
            <div className="card-header">Profile</div>
            <div className="card-body">
              <div className="d-flex align-items-center gap-3 mb-4">
                <Avatar name={user.name} size={56} />
                <div><div className="fw-semibold">{user.name}</div><div className="small text-secondary">{user.userName} · {user.roleName}{user.teamName ? ` · ${user.teamName}` : ''}</div></div>
              </div>
              <div className="mb-3"><label className="form-label" htmlFor="p-email">Email</label><input id="p-email" className="form-control" value={user.email} disabled /></div>
              <div className="mb-3"><label className="form-label" htmlFor="p-name">Name</label><input id="p-name" className="form-control" value={profile.name} onChange={(e) => setProfile({ ...profile, name: e.target.value })} required minLength={2} /></div>
              <div className="mb-3"><label className="form-label" htmlFor="p-mobile">Mobile</label><input id="p-mobile" type="tel" className="form-control" value={profile.mobile} onChange={(e) => setProfile({ ...profile, mobile: e.target.value })} /></div>
            </div>
            <div className="card-footer bg-white text-end"><SubmitButton busy={busy === 'profile'}>Save profile</SubmitButton></div>
          </form>
        </div>
        <div className="col-lg-6">
          <form className="card h-100" onSubmit={changePassword}>
            <div className="card-header">Change password</div>
            <div className="card-body">
              <PasswordInput id="p-cur" label="Current password" value={pw.currentPassword} onChange={(v) => setPw({ ...pw, currentPassword: v })} />
              <PasswordInput id="p-new" label="New password" value={pw.newPassword} onChange={(v) => setPw({ ...pw, newPassword: v })} autoComplete="new-password" showPolicy />
              <PasswordInput id="p-new2" label="Confirm new password" value={pw.confirm} onChange={(v) => setPw({ ...pw, confirm: v })} autoComplete="new-password" />
            </div>
            <div className="card-footer bg-white text-end"><SubmitButton busy={busy === 'pw'}>Change password</SubmitButton></div>
          </form>
        </div>
      </div>
    </>
  );
}

export function NotFoundPage() {
  return (
    <div className="card"><div className="card-body">
      <EmptyState icon="bi-signpost-split" title="Page not found"><Link to="/">Go to dashboard</Link></EmptyState>
    </div></div>
  );
}
