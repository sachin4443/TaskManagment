import { useEffect, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { useToast } from '../context/ToastContext';
import { useAsync, useDebounced } from '../components/hooks';
import PermissionMatrix from '../components/PermissionMatrix';
import { Avatar, ConfirmDialog, EmptyState, ErrorAlert, Modal, PageHeader, Pagination, Spinner, UserStatusBadge } from '../components/ui';
import { formatDate, passwordProblems, relativeTime } from '../utils/format';
import { PasswordInput } from './AuthPages';

function UserFormModal({ show, user, roles, teams, onClose, onSaved }) {
  const toast = useToast();
  const editing = !!user;
  const empty = { userName: '', name: '', email: '', mobile: '', teamId: '', roleId: '', password: '', sendWelcomeEmail: true };
  const [form, setForm] = useState(empty);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  useEffect(() => {
    if (!show) return;
    setError('');
    const employee = roles.find((r) => r.name === 'Employee');
    setForm(user ? { ...empty, ...user, mobile: user.mobile || '', teamId: user.teamId ?? '', roleId: user.roleId }
      : { ...empty, roleId: employee?.id ?? '' });
  }, [show, user]); // eslint-disable-line
  // Roles may arrive after the modal opened: default new users to the Employee role once they do.
  useEffect(() => {
    if (show && !user && !form.roleId && roles.length) {
      const employee = roles.find((r) => r.name === 'Employee') || roles.find((r) => r.canAssign);
      if (employee) setForm((f) => ({ ...f, roleId: employee.id }));
    }
  }, [show, user, roles, form.roleId]);
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e.target.type === 'checkbox' ? e.target.checked : e.target.value }));

  const submit = async (e) => {
    e.preventDefault();
    setError('');
    if (!editing && form.password && passwordProblems(form.password).length) return setError('Password does not meet the policy.');
    setBusy(true);
    const body = {
      name: form.name, email: form.email, mobile: form.mobile || null,
      teamId: form.teamId ? Number(form.teamId) : null, roleId: Number(form.roleId),
    };
    try {
      if (editing) await api.put(`/users/${user.id}`, body);
      else await api.post('/users', { ...body, userName: form.userName, password: form.password || null, sendWelcomeEmail: form.sendWelcomeEmail });
      toast.success(editing ? 'User updated.' : 'User created.');
      onSaved();
      onClose();
    } catch (err) { setError(err.message); } finally { setBusy(false); }
  };

  return (
    <Modal show={show} title={editing ? `Edit ${user.name}` : 'Create user'} onClose={onClose} size="lg"
      footer={<><button className="btn btn-light" onClick={onClose}>Cancel</button><button className="btn btn-primary" form="user-form" type="submit" disabled={busy}>{busy && <span className="spinner-border spinner-border-sm me-1" />}{editing ? 'Save' : 'Create user'}</button></>}>
      {error && <div className="alert alert-danger py-2">{error}</div>}
      <form id="user-form" onSubmit={submit} className="row g-3">
        <div className="col-md-6">
          <label className="form-label" htmlFor="u-user">User ID</label>
          <input id="u-user" className="form-control" value={form.userName} onChange={set('userName')} required disabled={editing} pattern="[A-Za-z0-9._\-]{3,64}" />
        </div>
        <div className="col-md-6">
          <label className="form-label" htmlFor="u-name">Name</label>
          <input id="u-name" className="form-control" value={form.name} onChange={set('name')} required minLength={2} maxLength={150} />
        </div>
        <div className="col-md-6">
          <label className="form-label" htmlFor="u-email">Email</label>
          <input id="u-email" type="email" className="form-control" value={form.email} onChange={set('email')} required />
        </div>
        <div className="col-md-6">
          <label className="form-label" htmlFor="u-mobile">Mobile</label>
          <input id="u-mobile" type="tel" className="form-control" value={form.mobile} onChange={set('mobile')} pattern="\+?[0-9][0-9 \-]{6,19}" />
        </div>
        <div className="col-md-6">
          <label className="form-label" htmlFor="u-team">Team</label>
          <select id="u-team" className="form-select" value={form.teamId} onChange={set('teamId')}>
            <option value="">— No team —</option>
            {teams.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
          </select>
        </div>
        <div className="col-md-6">
          <label className="form-label" htmlFor="u-role">Role</label>
          <select id="u-role" className="form-select" value={form.roleId} onChange={set('roleId')} required disabled={user?.isRootAdmin}>
            <option value="">— Select —</option>
            {roles.map((r) => <option key={r.id} value={r.id} disabled={!r.canAssign}>{r.name}{!r.canAssign ? ' (not permitted)' : ''}</option>)}
          </select>
        </div>
        {!editing && (
          <>
            <div className="col-md-6">
              <PasswordInput id="u-pw" label="Initial password (optional)" value={form.password} onChange={(v) => setForm((f) => ({ ...f, password: v }))} autoComplete="new-password" showPolicy required={false} />
            </div>
            <div className="col-md-6 d-flex align-items-center">
              <div className="form-check">
                <input className="form-check-input" type="checkbox" id="u-welcome" checked={form.sendWelcomeEmail} onChange={set('sendWelcomeEmail')} />
                <label className="form-check-label" htmlFor="u-welcome">Email a link to set the password</label>
              </div>
            </div>
          </>
        )}
      </form>
    </Modal>
  );
}

function PermissionsModal({ show, user, onClose }) {
  const toast = useToast();
  const [modules, setModules] = useState([]);
  const [data, setData] = useState(null);
  const [value, setValue] = useState({});
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    if (!show || !user) return;
    setData(null);
    Promise.all([api.get('/roles/modules'), api.get(`/users/${user.id}/permissions`)]).then(([m, p]) => {
      setModules(m); setData(p); setValue(p.customPermissions);
    }).catch((e) => toast.error(e.message));
  }, [show, user]); // eslint-disable-line
  const save = async () => {
    setBusy(true);
    try { await api.put(`/users/${user.id}/permissions`, { permissions: value }); toast.success('Permissions saved.'); onClose(); }
    catch (e) { toast.error(e.message); } finally { setBusy(false); }
  };
  return (
    <Modal show={show} title={`Custom permissions — ${user?.name}`} onClose={onClose} size="xl"
      footer={<><button className="btn btn-light" onClick={onClose}>Cancel</button><button className="btn btn-primary" onClick={save} disabled={busy || !data}>Save permissions</button></>}>
      <p className="small text-secondary">Rights from the user's role (<strong>{user?.roleName}</strong>) are shown locked. Tick additional module rights to grant them to this user only.</p>
      {!data ? <Spinner /> : <PermissionMatrix modules={modules} value={value} onChange={setValue} inherited={data.rolePermissions} />}
    </Modal>
  );
}

const TABS = ['', 'Pending', 'Active', 'Inactive', 'Rejected'];

export default function UsersPage() {
  const { can, user: me } = useAuth();
  const toast = useToast();
  const [params, setParams] = useSearchParams();
  const status = params.get('status') || '';
  const [search, setSearch] = useState('');
  const [teamId, setTeamId] = useState('');
  const [roleId, setRoleId] = useState('');
  const [page, setPage] = useState(1);
  const q = useDebounced(search);
  const [modal, setModal] = useState(null); // {type, user}
  const [reason, setReason] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [busy, setBusy] = useState(false);

  const counts = useAsync(() => api.get('/users/counts'), []);
  const roles = useAsync(() => api.get('/roles').catch(() => []), []);
  const teams = useAsync(() => api.get('/teams').catch(() => []), []);
  const { data, loading, error, reload } = useAsync(
    () => api.get('/users', { status, search: q, teamId, roleId, page, pageSize: 20 }), [status, q, teamId, roleId, page]);
  const refresh = () => { reload(); counts.reload(); };
  const close = () => { setModal(null); setReason(''); setNewPassword(''); };

  const act = async (fn, msg) => {
    setBusy(true);
    try { await fn(); toast.success(msg); close(); refresh(); }
    catch (e) { toast.error(e.message); } finally { setBusy(false); }
  };
  const approve = (u) => act(() => api.post(`/users/${u.id}/approve`), `${u.name} approved.`);

  const exportUsers = () => api.download('/users/export', { status, search: q, teamId, roleId }, 'users.xlsx').catch((e) => toast.error(e.message));

  return (
    <>
      <PageHeader title="Users" icon="bi-person-gear" subtitle="Create, approve and manage user accounts">
        {can('Users', 'Export') && <button className="btn btn-outline-secondary btn-sm" onClick={exportUsers}><i className="bi bi-download me-1" />Export</button>}
        {can('Users', 'Add') && <Link to="/users/import" className="btn btn-outline-primary btn-sm"><i className="bi bi-file-earmark-excel me-1" />Import from Excel</Link>}
        {can('Users', 'Add') && <button className="btn btn-primary btn-sm" onClick={() => setModal({ type: 'form' })}><i className="bi bi-person-plus me-1" />New user</button>}
      </PageHeader>

      <ul className="nav nav-pills mb-3 flex-nowrap overflow-auto">
        {TABS.map((t) => (
          <li className="nav-item" key={t}>
            <button className={`nav-link text-nowrap ${status === t ? 'active' : ''}`} onClick={() => { setParams(t ? { status: t } : {}); setPage(1); }}>
              {t || 'All'}
              {t && counts.data && <span className={`badge ms-1 ${status === t ? 'text-bg-light' : t === 'Pending' && counts.data[t] ? 'text-bg-warning' : 'text-bg-secondary'}`}>{counts.data[t]}</span>}
            </button>
          </li>
        ))}
      </ul>

      <div className="card mb-3"><div className="card-body row g-2">
        <div className="col-md-6"><input className="form-control" placeholder="Search name, User ID, email or mobile" value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} aria-label="Search users" /></div>
        <div className="col-6 col-md-3">
          <select className="form-select" value={teamId} onChange={(e) => { setTeamId(e.target.value); setPage(1); }} aria-label="Team">
            <option value="">All teams</option><option value="0">No team</option>
            {(teams.data || []).map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
          </select>
        </div>
        <div className="col-6 col-md-3">
          <select className="form-select" value={roleId} onChange={(e) => { setRoleId(e.target.value); setPage(1); }} aria-label="Role">
            <option value="">All roles</option>
            {(roles.data || []).map((r) => <option key={r.id} value={r.id}>{r.name}</option>)}
          </select>
        </div>
      </div></div>

      <ErrorAlert error={error} onRetry={reload} />
      <div className="card">
        {loading && !data ? <Spinner /> : data?.items.length === 0 ? <EmptyState icon="bi-people" title="No users found" /> : data && (
          <div className="table-responsive">
            <table className="table table-hover align-middle mb-0">
              <thead><tr><th>User</th><th className="d-none d-md-table-cell">Contact</th><th>Team</th><th>Role</th><th>Status</th><th className="d-none d-lg-table-cell">Last login</th><th className="text-end">Actions</th></tr></thead>
              <tbody>
                {data.items.map((u) => (
                  <tr key={u.id}>
                    <td>
                      <div className="d-flex align-items-center gap-2">
                        <Avatar name={u.name} />
                        <div className="min-w-0"><div className="fw-medium text-truncate">{u.name}</div><div className="small text-secondary">{u.userName}</div></div>
                      </div>
                    </td>
                    <td className="d-none d-md-table-cell small"><div>{u.email}</div><div className="text-secondary">{u.mobile || '—'}</div></td>
                    <td>{u.teamName || <span className="text-secondary">—</span>}</td>
                    <td>{u.isRootAdmin ? <span className="badge text-bg-dark">Root Admin</span> : u.roleName}{u.hasCustomPermissions && <i className="bi bi-shield-plus text-primary ms-1" title="Has custom permissions" />}</td>
                    <td><UserStatusBadge status={u.status} />{u.statusReason && <div className="small text-secondary text-truncate" style={{ maxWidth: 160 }} title={u.statusReason}>{u.statusReason}</div>}</td>
                    <td className="d-none d-lg-table-cell small text-secondary" title={formatDate(u.lastLoginAt)}>{u.lastLoginAt ? relativeTime(u.lastLoginAt) : 'Never'}</td>
                    <td className="text-end text-nowrap">
                      {u.status === 'Pending' && can('Users', 'Approve') && (
                        <>
                          <button className="btn btn-sm btn-success me-1" onClick={() => approve(u)} disabled={busy}><i className="bi bi-check-lg" /> Approve</button>
                          <button className="btn btn-sm btn-outline-danger me-1" onClick={() => setModal({ type: 'reject', user: u })}><i className="bi bi-x-lg" /> Reject</button>
                        </>
                      )}
                      {u.status === 'Rejected' && can('Users', 'Approve') && <button className="btn btn-sm btn-outline-success me-1" onClick={() => approve(u)}>Approve</button>}
                      <UserActions u={u} me={me} can={can} onAction={(type) => setModal({ type, user: u })}
                        onActivate={() => act(() => api.post(`/users/${u.id}/activate`), `${u.name} activated.`)}
                        onReset={() => act(() => api.post(`/users/${u.id}/send-reset-link`), 'Set-password link emailed.')} />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
      {data && <Pagination page={page} pageSize={data.pageSize} total={data.total} onChange={setPage} />}

      <UserFormModal show={modal?.type === 'form' || modal?.type === 'edit'} user={modal?.type === 'edit' ? modal.user : null}
        roles={roles.data || []} teams={teams.data || []} onClose={close} onSaved={refresh} />
      <PermissionsModal show={modal?.type === 'permissions'} user={modal?.user} onClose={close} />
      <ConfirmDialog show={modal?.type === 'reject'} title={`Reject ${modal?.user?.name}`} confirmText="Reject" busy={busy} onClose={close}
        onConfirm={() => act(() => api.post(`/users/${modal.user.id}/reject`, { reason }), 'Registration rejected.')}>
        <label className="form-label" htmlFor="rej-reason">Reason (emailed to the user)</label>
        <textarea id="rej-reason" className="form-control" rows={3} value={reason} onChange={(e) => setReason(e.target.value)} maxLength={500} />
      </ConfirmDialog>
      <ConfirmDialog show={modal?.type === 'deactivate'} title={`Deactivate ${modal?.user?.name}`} confirmText="Deactivate" busy={busy} onClose={close}
        message="The user will be signed out immediately and can no longer sign in."
        onConfirm={() => act(() => api.post(`/users/${modal.user.id}/deactivate`, { reason }), 'User deactivated.')}>
        <label className="form-label" htmlFor="deact-reason">Reason (optional)</label>
        <input id="deact-reason" className="form-control" value={reason} onChange={(e) => setReason(e.target.value)} maxLength={500} />
      </ConfirmDialog>
      <ConfirmDialog show={modal?.type === 'delete'} title={`Delete ${modal?.user?.name}`} confirmText="Delete" busy={busy} onClose={close}
        message="Users without task history can be deleted permanently. Otherwise, deactivate them instead."
        onConfirm={() => act(() => api.del(`/users/${modal.user.id}`), 'User deleted.')} />
      <ConfirmDialog show={modal?.type === 'password'} title={`Set password for ${modal?.user?.name}`} confirmText="Set password" variant="primary" busy={busy} onClose={close}
        onConfirm={() => act(() => api.post(`/users/${modal.user.id}/set-password`, { password: newPassword }), 'Password updated.')}>
        <PasswordInput id="adm-pw" label="New password" value={newPassword} onChange={setNewPassword} autoComplete="new-password" showPolicy />
      </ConfirmDialog>
    </>
  );
}

function UserActions({ u, me, can, onAction, onActivate, onReset }) {
  const [open, setOpen] = useState(false);
  const isSelf = u.id === me.id;
  const items = [
    can('Users', 'Edit') && (!u.isRootAdmin || me.isRootAdmin) && { label: 'Edit', icon: 'bi-pencil', run: () => onAction('edit') },
    me.isRootAdmin && !u.isRootAdmin && { label: 'Custom permissions', icon: 'bi-shield-lock', run: () => onAction('permissions') },
    can('Users', 'Edit') && u.status === 'Active' && !u.isRootAdmin && { label: 'Set password', icon: 'bi-key', run: () => onAction('password') },
    can('Users', 'Edit') && u.status === 'Active' && { label: 'Email set-password link', icon: 'bi-envelope', run: onReset },
    can('Users', 'Edit') && u.status === 'Active' && !isSelf && !u.isRootAdmin && { label: 'Deactivate', icon: 'bi-person-dash', run: () => onAction('deactivate'), danger: true },
    can('Users', 'Edit') && u.status === 'Inactive' && { label: 'Activate', icon: 'bi-person-check', run: onActivate },
    can('Users', 'Delete') && !isSelf && !u.isRootAdmin && { label: 'Delete', icon: 'bi-trash', run: () => onAction('delete'), danger: true },
  ].filter(Boolean);
  if (!items.length) return null;
  return (
    <div className="dropdown d-inline-block" onBlur={(e) => { if (!e.currentTarget.contains(e.relatedTarget)) setOpen(false); }}>
      <button className="btn btn-sm btn-light" onClick={() => setOpen((o) => !o)} aria-label={`Actions for ${u.name}`}><i className="bi bi-three-dots" /></button>
      {open && (
        <div className="dropdown-menu dropdown-menu-end show shadow-sm" style={{ right: 0, left: 'auto' }}>
          {items.map((i) => (
            <button key={i.label} className={`dropdown-item ${i.danger ? 'text-danger' : ''}`} onClick={() => { setOpen(false); i.run(); }}>
              <i className={`bi ${i.icon} me-2`} />{i.label}
            </button>
          ))}
        </div>
      )}
    </div>
  );
}
